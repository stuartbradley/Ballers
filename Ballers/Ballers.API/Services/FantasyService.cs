using Ballers.API.Data;
using Ballers.API.Models;
using Ballers.Shared;
using Microsoft.EntityFrameworkCore;
using static Ballers.API.Services.FantasyRules;

namespace Ballers.API.Services
{
    public interface IFantasyService
    {
        /// <summary>The numbers and the gameweeks. Null when no season is running.</summary>
        Task<FantasyRulesDto?> GetRulesAsync(DateTime now);
        Task<List<FantasyPlayerDto>> GetPlayersAsync(DateTime now);
        /// <summary>Null when the account has no team this season.</summary>
        Task<MyFantasyTeamDto?> GetMyTeamAsync(string userId, DateTime now);
        Task<Outcome<MyFantasyTeamDto>> CreateTeamAsync(string userId, CreateFantasyTeamRequest request, DateTime now);
        Task<Outcome<MyFantasyTeamDto>> SaveTeamAsync(string userId, SaveFantasyTeamRequest request, DateTime now);
        Task<FantasyTableDto> GetTableAsync(string? userId, DateTime now);
        /// <summary>
        /// A team as it was locked for a gameweek (the latest locked one by
        /// default). Null for a team that doesn't exist or has nothing locked:
        /// nobody sees a squad before its deadline.
        /// </summary>
        Task<FantasyTeamViewDto?> GetTeamViewAsync(int teamId, int? gameweek, DateTime now);
        Task<FantasySettingsDto> GetSettingsAsync();
        Task<Outcome> UpdateSettingsAsync(FantasySettingsDto settings);
    }

    /// <summary>
    /// The fantasy league. Nothing about scores is stored: each request loads
    /// the season's stats and works every player's points out afresh from
    /// <see cref="FantasyRules"/>, so a corrected stat sheet, an undone
    /// walkover or a changed scoring setting puts every fantasy score right.
    ///
    /// What is stored is what each team picked. A team's picks are its squad
    /// for the next deadline; as each deadline passes, the squad is copied into
    /// a <see cref="FantasyGameweekEntry"/>. That copy is made lazily, by
    /// whichever request next touches the team, and always before the picks
    /// can change, so the copy is the squad as it stood at the deadline.
    /// </summary>
    public class FantasyService : IFantasyService
    {
        private readonly ApplicationDbContext _db;

        public FantasyService(ApplicationDbContext db) => _db = db;

        // ── The season, loaded once per request ──────────────────────────

        private sealed record PlayerInfo(int Id, string Name, int Number, string Position, int TeamId,
            string TeamName, bool IsActive, int PhotoLength, int? CardOverall);

        private sealed class SeasonData
        {
            public int Id;
            public FantasySettings Settings = null!;
            public IReadOnlyList<Gameweek> Gameweeks = Array.Empty<Gameweek>();
            public Dictionary<int, PlayerInfo> Players = new();
            public HashSet<int> SeasonTeams = new();
            // Points per player per finished fixture they were in the squad for.
            public Dictionary<int, List<(int FixtureId, DateTime Start, int Points)>> Games = new();
            public Dictionary<int, int> GameweekOfFixture = new();
            // Fixtures with stats in, so a pick with no game yet shows no score rather than 0.
            public HashSet<int> PlayedFixtures = new();
            public Dictionary<int, (int Home, int Away)> FixtureTeams = new();

            public bool IsEligible(PlayerInfo p) => p.IsActive && SeasonTeams.Contains(p.TeamId);

            public decimal PriceOf(PlayerInfo p)
                => FantasyRules.Price(p.Position, p.CardOverall,
                    Games.TryGetValue(p.Id, out var g) ? g.Select(x => x.Points).ToList() : Array.Empty<int>());

            /// <summary>A player's points in a gameweek; null if their side has played nothing in it yet.</summary>
            public int? PointsIn(int playerId, int gameweek)
            {
                if (!Players.TryGetValue(playerId, out var p)) return null;
                var gw = Gameweeks.FirstOrDefault(g => g.Number == gameweek);
                if (gw == null) return null;

                var teamPlayed = gw.FixtureIds.Any(id => PlayedFixtures.Contains(id)
                    && FixtureTeams.TryGetValue(id, out var t) && (t.Home == p.TeamId || t.Away == p.TeamId));
                var scored = Games.TryGetValue(playerId, out var games)
                    ? games.Where(g => GameweekOfFixture.GetValueOrDefault(g.FixtureId) == gameweek).ToList()
                    : new();
                if (!teamPlayed && scored.Count == 0) return null;
                return scored.Sum(g => g.Points);
            }

            public int TotalOf(int playerId)
                => Games.TryGetValue(playerId, out var g) ? g.Sum(x => x.Points) : 0;

            public decimal FormOf(int playerId)
                => Games.TryGetValue(playerId, out var g) && g.Count > 0
                    ? Math.Round((decimal)g.TakeLast(FormGames).Average(x => x.Points), 1)
                    : 0m;

            /// <summary>What a locked entry scored: captaincy in, transfer cost out.</summary>
            public int EntryPoints(FantasyGameweekEntry e)
            {
                var multiplier = CaptainMultiplier(e.Chip);
                var points = e.Picks.Sum(p =>
                    (PointsIn(p.PlayerId, e.Gameweek) ?? 0) * (p.PlayerId == e.CaptainPlayerId ? multiplier : 1));
                return points - e.TransferCost;
            }

            public int TotalOf(FantasyTeam t)
                => t.Entries.Where(e => e.Gameweek >= t.FirstGameweek).Sum(EntryPoints);
        }

        private async Task<FantasySettings> SettingsAsync()
        {
            var s = await _db.FantasySettings.FirstOrDefaultAsync();
            if (s != null) return s;
            s = new FantasySettings();
            _db.FantasySettings.Add(s);
            await _db.SaveChangesAsync();
            return s;
        }

        private async Task<SeasonData?> LoadSeasonAsync()
        {
            var seasonId = await _db.Seasons.Where(s => s.IsActive).Select(s => (int?)s.Id).FirstOrDefaultAsync();
            if (seasonId == null) return null;

            var season = new SeasonData { Id = seasonId.Value, Settings = await SettingsAsync() };

            var fixtures = await _db.Fixtures.AsNoTracking()
                .Where(f => f.SeasonId == season.Id)
                .Select(f => new
                {
                    f.Id, f.IsKnockout, f.KnockoutRound, f.Kickoff, f.WindowStart, f.WindowEnd,
                    f.HomeTeamId, f.AwayTeamId, f.HomeScore, f.AwayScore, f.IsPlayed
                })
                .ToListAsync();

            season.Gameweeks = BuildGameweeks(fixtures.Select(f => new FixtureSlot(
                f.Id, f.WindowStart, f.IsKnockout, f.KnockoutRound,
                f.Kickoff ?? f.WindowStart,
                f.Kickoff?.AddHours(3) ?? f.WindowEnd)), season.Settings.DeadlineMinutesBefore);
            foreach (var gw in season.Gameweeks)
                foreach (var id in gw.FixtureIds)
                    season.GameweekOfFixture[id] = gw.Number;

            foreach (var f in fixtures)
            {
                season.SeasonTeams.Add(f.HomeTeamId);
                season.SeasonTeams.Add(f.AwayTeamId);
                season.FixtureTeams[f.Id] = (f.HomeTeamId, f.AwayTeamId);
                if (f.IsPlayed) season.PlayedFixtures.Add(f.Id);
            }

            var teamNames = await _db.Teams.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Name);
            var cards = await _db.PlayerCards.AsNoTracking().ToListAsync();
            var overall = cards.GroupBy(c => c.PlayerId)
                .ToDictionary(g => g.Key, g => PlayerAttributes.ComputeOverall(g.First()));

            season.Players = (await _db.Players.AsNoTracking()
                .Select(p => new
                {
                    p.Id, p.Name, p.Number, p.Position, p.TeamId, p.IsActive,
                    PhotoLength = p.ProfileImageBase64 == null ? 0 : p.ProfileImageBase64.Length
                })
                .ToListAsync())
                .ToDictionary(p => p.Id, p => new PlayerInfo(p.Id, p.Name, p.Number, p.Position, p.TeamId,
                    teamNames.GetValueOrDefault(p.TeamId, ""), p.IsActive, p.PhotoLength,
                    overall.TryGetValue(p.Id, out var o) ? o : null));

            // Every finished game: who was in each squad, and their stat line.
            var played = fixtures.Where(f => f.IsPlayed).ToDictionary(f => f.Id);
            var playedIds = played.Keys.ToList();
            var squads = await _db.FixturePlayers.AsNoTracking()
                .Where(fp => playedIds.Contains(fp.FixtureId))
                .Select(fp => new { fp.FixtureId, fp.PlayerId })
                .ToListAsync();
            var stats = await _db.FixturePlayerStats.AsNoTracking()
                .Where(s => playedIds.Contains(s.FixtureId))
                .ToListAsync();
            var statOf = stats.GroupBy(s => (s.FixtureId, s.PlayerId)).ToDictionary(g => g.Key, g => g.First());

            var appearances = squads.Select(s => (s.FixtureId, s.PlayerId))
                .Concat(stats.Select(s => (s.FixtureId, s.PlayerId)))
                .Distinct();

            foreach (var (fixtureId, playerId) in appearances)
            {
                if (!season.Players.TryGetValue(playerId, out var p)) continue;
                var f = played[fixtureId];
                statOf.TryGetValue((fixtureId, playerId), out var st);

                // Goals the player's side let in. A player who has since moved
                // club matches neither side; they get no clean sheet for it.
                var conceded = p.TeamId == f.HomeTeamId ? f.AwayScore
                    : p.TeamId == f.AwayTeamId ? f.HomeScore
                    : 1;

                var line = new MatchLine(st?.Goals ?? 0, st?.OwnGoals ?? 0, st?.Assists ?? 0,
                    st?.YellowCards ?? false, st?.RedCard ?? false, st?.ManOfTheMatch ?? false, conceded);

                if (!season.Games.TryGetValue(playerId, out var list))
                    season.Games[playerId] = list = new();
                list.Add((fixtureId, f.Kickoff ?? f.WindowStart, Score(p.Position, line, season.Settings)));
            }
            foreach (var list in season.Games.Values)
                list.Sort((a, b) => a.Start.CompareTo(b.Start));

            return season;
        }

        // ── Locking squads at each deadline ──────────────────────────────

        /// <summary>
        /// Copies the squad into an entry for every deadline that has passed
        /// since the team was last locked, settling transfers and chips as it
        /// goes. Returns whether anything changed.
        /// </summary>
        private static bool LockPassedGameweeks(FantasyTeam team, SeasonData season, DateTime now)
        {
            var changed = false;
            foreach (var gw in season.Gameweeks.Where(g => g.Deadline <= now && g.Number > team.LastLockedGameweek))
            {
                changed = true;
                team.LastLockedGameweek = gw.Number;
                if (gw.Number < team.FirstGameweek) continue;

                var pending = team.PendingGameweek == gw.Number;
                var transfers = pending ? team.PendingTransfers : 0;
                var chip = pending ? team.PendingChip : null;
                var (cost, freeAfter) = SettleTransfers(transfers, team.FreeTransfers,
                    gw.Number == team.FirstGameweek, chip, season.Settings);

                team.Entries.Add(new FantasyGameweekEntry
                {
                    Gameweek = gw.Number,
                    CaptainPlayerId = team.Picks.FirstOrDefault(p => p.IsCaptain)?.PlayerId,
                    Chip = chip,
                    TransfersMade = transfers,
                    TransferCost = cost,
                    Picks = team.Picks.Select(p => new FantasyEntryPick { PlayerId = p.PlayerId }).ToList()
                });

                if (chip == Wildcard)
                {
                    if (IsFirstHalf(gw.Number, season.Gameweeks)) team.WildcardFirstHalfUsed = true;
                    else team.WildcardSecondHalfUsed = true;
                }
                if (chip == TripleCaptain) team.TripleCaptainUsed = true;

                team.FreeTransfers = freeAfter;
                if (pending)
                {
                    team.PendingGameweek = null;
                    team.PendingTransfers = 0;
                    team.PendingChip = null;
                }
            }
            return changed;
        }

        private IQueryable<FantasyTeam> TeamsWithEverything()
            => _db.FantasyTeams
                .Include(t => t.Picks)
                .Include(t => t.Entries).ThenInclude(e => e.Picks);

        private async Task<FantasyTeam?> LoadAndLockAsync(string userId, SeasonData season, DateTime now)
        {
            var team = await TeamsWithEverything()
                .FirstOrDefaultAsync(t => t.UserId == userId && t.SeasonId == season.Id);
            if (team != null && LockPassedGameweeks(team, season, now))
                await _db.SaveChangesAsync();
            return team;
        }

        private async Task<List<FantasyTeam>> LoadAndLockAllAsync(SeasonData season, DateTime now)
        {
            var teams = await TeamsWithEverything().Where(t => t.SeasonId == season.Id).ToListAsync();
            var changed = false;
            foreach (var t in teams)
                changed |= LockPassedGameweeks(t, season, now);
            if (changed) await _db.SaveChangesAsync();
            return teams;
        }

        // ── Reads ────────────────────────────────────────────────────────

        public async Task<FantasyRulesDto?> GetRulesAsync(DateTime now)
        {
            var season = await LoadSeasonAsync();
            if (season == null) return null;

            var next = Next(season.Gameweeks, now);
            return new FantasyRulesDto
            {
                Budget = season.Settings.Budget,
                SquadSize = SquadSize,
                MaxPerClub = season.Settings.MaxPerClub,
                TransferPenalty = season.Settings.TransferPenalty,
                MaxBankedTransfers = season.Settings.MaxBankedTransfers,
                Scoring = ToScoringDto(season.Settings),
                Gameweeks = season.Gameweeks.Select(g => new FantasyGameweekDto
                {
                    Number = g.Number,
                    Deadline = g.Deadline,
                    IsLocked = g.Deadline <= now
                }).ToList(),
                CurrentGameweek = Current(season.Gameweeks, now)?.Number,
                NextGameweek = next?.Number,
                NextDeadline = next?.Deadline
            };
        }

        public async Task<List<FantasyPlayerDto>> GetPlayersAsync(DateTime now)
        {
            var season = await LoadSeasonAsync();
            if (season == null) return new();

            return season.Players.Values
                .Where(season.IsEligible)
                .Select(p => new FantasyPlayerDto
                {
                    PlayerId = p.Id,
                    Name = p.Name,
                    Number = p.Number,
                    Position = p.Position,
                    TeamId = p.TeamId,
                    TeamName = p.TeamName,
                    Price = season.PriceOf(p),
                    TotalPoints = season.TotalOf(p.Id),
                    Form = season.FormOf(p.Id),
                    ImageUrl = StoredImages.PlayerUrl(p.Id, p.PhotoLength)
                })
                .OrderByDescending(p => p.Price)
                .ThenByDescending(p => p.TotalPoints)
                .ThenBy(p => p.Name)
                .ToList();
        }

        public async Task<MyFantasyTeamDto?> GetMyTeamAsync(string userId, DateTime now)
        {
            var season = await LoadSeasonAsync();
            if (season == null) return null;
            var team = await LoadAndLockAsync(userId, season, now);
            if (team == null) return null;

            var all = await LoadAndLockAllAsync(season, now);
            return ToMyTeamDto(team, season, all, now);
        }

        public async Task<FantasyTableDto> GetTableAsync(string? userId, DateTime now)
        {
            var season = await LoadSeasonAsync();
            if (season == null) return new();

            var teams = await LoadAndLockAllAsync(season, now);
            var current = Current(season.Gameweeks, now)?.Number;
            var names = await ManagerNamesAsync(teams.Select(t => t.UserId));

            var rows = teams.Select(t => new FantasyTableRowDto
            {
                TeamId = t.Id,
                TeamName = t.Name,
                ManagerName = names.GetValueOrDefault(t.UserId, ""),
                TotalPoints = season.TotalOf(t),
                LastGameweekPoints = current is int gw && t.Entries.FirstOrDefault(e => e.Gameweek == gw) is { } e
                    ? season.EntryPoints(e) : 0,
                IsMine = t.UserId == userId
            })
            .OrderByDescending(r => r.TotalPoints)
            .ThenBy(r => r.TeamName)
            .ToList();

            foreach (var r in rows)
                r.Rank = rows.Count(o => o.TotalPoints > r.TotalPoints) + 1;

            var winners = new List<FantasyTableRowDto>();
            if (current != null && rows.Count > 0)
            {
                var best = rows.Max(r => r.LastGameweekPoints);
                winners = rows.Where(r => r.LastGameweekPoints == best).ToList();
            }

            return new FantasyTableDto { Gameweek = current, Rows = rows, GameweekWinners = winners };
        }

        public async Task<FantasyTeamViewDto?> GetTeamViewAsync(int teamId, int? gameweek, DateTime now)
        {
            var season = await LoadSeasonAsync();
            if (season == null) return null;

            var team = await TeamsWithEverything().FirstOrDefaultAsync(t => t.Id == teamId && t.SeasonId == season.Id);
            if (team == null) return null;
            if (LockPassedGameweeks(team, season, now)) await _db.SaveChangesAsync();

            var entries = team.Entries.Where(e => e.Gameweek >= team.FirstGameweek).OrderBy(e => e.Gameweek).ToList();
            var entry = gameweek is int g ? entries.FirstOrDefault(e => e.Gameweek == g) : entries.LastOrDefault();
            if (entry == null) return null;

            var names = await ManagerNamesAsync(new[] { team.UserId });
            var multiplier = CaptainMultiplier(entry.Chip);
            var picks = entry.Picks
                .Where(p => season.Players.ContainsKey(p.PlayerId))
                .Select(p =>
                {
                    var info = season.Players[p.PlayerId];
                    var captain = p.PlayerId == entry.CaptainPlayerId;
                    var points = season.PointsIn(p.PlayerId, entry.Gameweek);
                    return ToPickDto(info, season, captain, points * (captain ? multiplier : 1));
                })
                .OrderBy(p => PositionOrder(p.Position))
                .ToList();

            return new FantasyTeamViewDto
            {
                Id = team.Id,
                Name = team.Name,
                ManagerName = names.GetValueOrDefault(team.UserId, ""),
                Gameweek = entry.Gameweek,
                Points = season.EntryPoints(entry),
                TransferCost = entry.TransferCost,
                Chip = entry.Chip,
                TotalPoints = season.TotalOf(team),
                Formation = Formation(picks.Select(p => p.Position)),
                Picks = picks,
                LockedGameweeks = entries.Select(e => e.Gameweek).ToList()
            };
        }

        // ── Writes ───────────────────────────────────────────────────────

        public async Task<Outcome<MyFantasyTeamDto>> CreateTeamAsync(string userId, CreateFantasyTeamRequest request, DateTime now)
        {
            var season = await LoadSeasonAsync();
            if (season == null) return Outcome.Conflict("There's no season running.");

            var next = Next(season.Gameweeks, now);
            if (next == null) return Outcome.Conflict("There are no gameweeks left this season.");

            if (await _db.FantasyTeams.AnyAsync(t => t.UserId == userId && t.SeasonId == season.Id))
                return Outcome.Conflict("You already have a team this season.");

            var name = (request.Name ?? "").Trim();
            if (name.Length is < 1 or > 30) return Outcome.Invalid("Give your team a name of up to 30 characters.");

            var (squad, problem) = CheckRequest(request.PlayerIds, request.CaptainId, season);
            if (problem != null) return Outcome.Invalid(problem);

            var cost = squad.Sum(season.PriceOf);
            if (cost > season.Settings.Budget)
                return Outcome.Invalid($"That team costs £{cost:0.0}m; the budget is £{season.Settings.Budget:0.0}m.");

            var team = new FantasyTeam
            {
                UserId = userId,
                SeasonId = season.Id,
                Name = name,
                Bank = season.Settings.Budget - cost,
                FirstGameweek = next.Number,
                LastLockedGameweek = next.Number - 1,
                FreeTransfers = 1,
                CreatedAt = now,
                Picks = squad.Select(p => new FantasyPick { PlayerId = p.Id, IsCaptain = p.Id == request.CaptainId }).ToList()
            };
            _db.FantasyTeams.Add(team);
            await _db.SaveChangesAsync();

            var all = await LoadAndLockAllAsync(season, now);
            return ToMyTeamDto(team, season, all, now);
        }

        public async Task<Outcome<MyFantasyTeamDto>> SaveTeamAsync(string userId, SaveFantasyTeamRequest request, DateTime now)
        {
            var season = await LoadSeasonAsync();
            if (season == null) return Outcome.Conflict("There's no season running.");

            var team = await LoadAndLockAsync(userId, season, now);
            if (team == null) return Outcome.NotFound("You haven't got a team yet.");

            var next = Next(season.Gameweeks, now);
            if (next == null) return Outcome.Conflict("The season's last deadline has passed.");

            var (squad, problem) = CheckRequest(request.PlayerIds, request.CaptainId, season, team.Picks.Select(p => p.PlayerId));
            if (problem != null) return Outcome.Invalid(problem);

            var unlimited = next.Number == team.FirstGameweek;

            // A pending entry for a gameweek that has since locked is stale.
            if (team.PendingGameweek != next.Number)
            {
                team.PendingGameweek = next.Number;
                team.PendingTransfers = 0;
                team.PendingChip = null;
            }

            var chip = string.IsNullOrWhiteSpace(request.Chip) ? null : request.Chip.Trim().ToLowerInvariant();
            if (chip != null && chip != team.PendingChip)
            {
                if (unlimited) return Outcome.Invalid("Chips can't be played in your first gameweek.");
                if (chip == Wildcard)
                {
                    var used = IsFirstHalf(next.Number, season.Gameweeks) ? team.WildcardFirstHalfUsed : team.WildcardSecondHalfUsed;
                    if (used) return Outcome.Invalid("You've already played your wildcard in this half of the season.");
                }
                else if (chip == TripleCaptain)
                {
                    if (team.TripleCaptainUsed) return Outcome.Invalid("You've already played your triple captain.");
                }
                else return Outcome.Invalid("That isn't a chip.");
            }

            var oldIds = team.Picks.Select(p => p.PlayerId).ToHashSet();
            var newIds = squad.Select(p => p.Id).ToHashSet();
            var outs = oldIds.Except(newIds).ToList();
            var ins = newIds.Except(oldIds).ToList();

            decimal bank;
            if (unlimited)
            {
                // Still building: the whole squad at today's prices.
                bank = season.Settings.Budget - squad.Sum(season.PriceOf);
            }
            else
            {
                bank = team.Bank
                    + outs.Sum(id => season.Players.TryGetValue(id, out var p) ? season.PriceOf(p) : 0m)
                    - ins.Sum(id => season.PriceOf(season.Players[id]));
            }
            if (bank < 0)
                return Outcome.Invalid($"That's £{-bank:0.0}m over budget.");

            team.Bank = bank;
            team.PendingChip = chip;
            if (!unlimited) team.PendingTransfers += ins.Count;

            _db.FantasyPicks.RemoveRange(team.Picks.Where(p => !newIds.Contains(p.PlayerId)));
            foreach (var pick in team.Picks.Where(p => newIds.Contains(p.PlayerId)))
                pick.IsCaptain = pick.PlayerId == request.CaptainId;
            foreach (var id in ins)
                team.Picks.Add(new FantasyPick { PlayerId = id, IsCaptain = id == request.CaptainId });

            await _db.SaveChangesAsync();

            var all = await LoadAndLockAllAsync(season, now);
            return ToMyTeamDto(team, season, all, now);
        }

        /// <summary>
        /// The requested squad, if it is one: real players still in the league
        /// this season, in a legal formation. Players already in the team are
        /// let through even if no longer eligible, so a manager with someone who
        /// left can still change their captain without being forced to sell.
        /// </summary>
        private static (List<PlayerInfo> Squad, string? Problem) CheckRequest(
            IReadOnlyCollection<int>? ids, int captainId, SeasonData season, IEnumerable<int>? alreadyOwned = null)
        {
            ids ??= Array.Empty<int>();
            var owned = alreadyOwned?.ToHashSet() ?? new HashSet<int>();
            var squad = new List<PlayerInfo>();
            foreach (var id in ids.Distinct())
            {
                if (!season.Players.TryGetValue(id, out var p) || (!season.IsEligible(p) && !owned.Contains(id)))
                    return (squad, "One of those players isn't available to pick.");
                squad.Add(p);
            }

            var problem = CheckSquad(
                ids.Select(id => season.Players.TryGetValue(id, out var p) ? new SquadPlayer(p.Id, p.Position, p.TeamId)
                    : new SquadPlayer(id, "", 0)).ToList(),
                captainId, season.Settings.MaxPerClub);
            return (squad, problem);
        }

        // ── Settings ─────────────────────────────────────────────────────

        public async Task<FantasySettingsDto> GetSettingsAsync()
        {
            var s = await SettingsAsync();
            return new FantasySettingsDto
            {
                Budget = s.Budget,
                MaxPerClub = s.MaxPerClub,
                TransferPenalty = s.TransferPenalty,
                MaxBankedTransfers = s.MaxBankedTransfers,
                DeadlineMinutesBefore = s.DeadlineMinutesBefore,
                Scoring = ToScoringDto(s)
            };
        }

        public async Task<Outcome> UpdateSettingsAsync(FantasySettingsDto dto)
        {
            if (dto.Budget is < 44m or > 200m) return Outcome.Invalid("The budget has to be between £44m and £200m.");
            if (dto.MaxPerClub is < 1 or > SquadSize) return Outcome.Invalid($"Players per club has to be between 1 and {SquadSize}.");
            if (dto.TransferPenalty < 0 || dto.MaxBankedTransfers < 1 || dto.DeadlineMinutesBefore < 0)
                return Outcome.Invalid("Those numbers can't be negative.");

            var s = await SettingsAsync();
            s.Budget = dto.Budget;
            s.MaxPerClub = dto.MaxPerClub;
            s.TransferPenalty = dto.TransferPenalty;
            s.MaxBankedTransfers = dto.MaxBankedTransfers;
            s.DeadlineMinutesBefore = dto.DeadlineMinutesBefore;

            var c = dto.Scoring;
            s.Appearance = c.Appearance;
            s.GoalGk = c.GoalGk;
            s.GoalDef = c.GoalDef;
            s.GoalMid = c.GoalMid;
            s.GoalFwd = c.GoalFwd;
            s.Assist = c.Assist;
            s.CleanSheetGk = c.CleanSheetGk;
            s.CleanSheetDef = c.CleanSheetDef;
            s.CleanSheetMid = c.CleanSheetMid;
            s.ConcededPerPointLost = Math.Max(0, c.ConcededPerPointLost);
            s.Motm = c.Motm;
            s.OwnGoal = c.OwnGoal;
            s.YellowCard = c.YellowCard;
            s.RedCard = c.RedCard;
            await _db.SaveChangesAsync();
            return Outcome.Ok;
        }

        // ── Shaping ──────────────────────────────────────────────────────

        private MyFantasyTeamDto ToMyTeamDto(FantasyTeam team, SeasonData season, List<FantasyTeam> all, DateTime now)
        {
            var next = Next(season.Gameweeks, now);
            var unlimited = next != null && next.Number == team.FirstGameweek;
            var pendingNow = next != null && team.PendingGameweek == next.Number;
            var pendingTransfers = pendingNow ? team.PendingTransfers : 0;
            var pendingChip = pendingNow ? team.PendingChip : null;
            var firstHalf = next == null || IsFirstHalf(next.Number, season.Gameweeks);

            var picks = team.Picks
                .Where(p => season.Players.ContainsKey(p.PlayerId))
                .Select(p => ToPickDto(season.Players[p.PlayerId], season, p.IsCaptain, null))
                .OrderBy(p => PositionOrder(p.Position))
                .ToList();

            var total = season.TotalOf(team);
            var totals = all.Select(season.TotalOf).ToList();

            return new MyFantasyTeamDto
            {
                Id = team.Id,
                Name = team.Name,
                Bank = team.Bank,
                TeamValue = picks.Sum(p => p.Price),
                FreeTransfers = team.FreeTransfers,
                PendingTransfers = pendingTransfers,
                PendingTransferCost = unlimited || pendingChip == Wildcard ? 0
                    : SettleTransfers(pendingTransfers, team.FreeTransfers, false, pendingChip, season.Settings).Cost,
                UnlimitedTransfers = unlimited,
                PendingChip = pendingChip,
                WildcardAvailable = !unlimited && !(firstHalf ? team.WildcardFirstHalfUsed : team.WildcardSecondHalfUsed),
                TripleCaptainAvailable = !unlimited && !team.TripleCaptainUsed,
                NextGameweek = next?.Number,
                NextDeadline = next?.Deadline,
                TotalPoints = total,
                Rank = team.Entries.Any(e => e.Gameweek >= team.FirstGameweek) ? totals.Count(t => t > total) + 1 : null,
                RankOf = all.Count,
                Formation = Formation(picks.Select(p => p.Position)),
                Picks = picks,
                History = team.Entries
                    .Where(e => e.Gameweek >= team.FirstGameweek)
                    .OrderBy(e => e.Gameweek)
                    .Select(e => new FantasyGameweekScoreDto
                    {
                        Gameweek = e.Gameweek,
                        Points = season.EntryPoints(e),
                        TransferCost = e.TransferCost,
                        Chip = e.Chip
                    })
                    .ToList()
            };
        }

        private static FantasyPickDto ToPickDto(PlayerInfo p, SeasonData season, bool captain, int? points) => new()
        {
            PlayerId = p.Id,
            Name = p.Name,
            Number = p.Number,
            Position = p.Position,
            TeamId = p.TeamId,
            TeamName = p.TeamName,
            Price = season.PriceOf(p),
            IsCaptain = captain,
            Points = points,
            ImageUrl = StoredImages.PlayerUrl(p.Id, p.PhotoLength)
        };

        private static int PositionOrder(string position) => (position ?? "").ToUpperInvariant() switch
        {
            "GK" => 0,
            "DEF" => 1,
            "MID" => 2,
            _ => 3
        };

        private static FantasyScoringDto ToScoringDto(FantasySettings s) => new()
        {
            Appearance = s.Appearance,
            GoalGk = s.GoalGk,
            GoalDef = s.GoalDef,
            GoalMid = s.GoalMid,
            GoalFwd = s.GoalFwd,
            Assist = s.Assist,
            CleanSheetGk = s.CleanSheetGk,
            CleanSheetDef = s.CleanSheetDef,
            CleanSheetMid = s.CleanSheetMid,
            ConcededPerPointLost = s.ConcededPerPointLost,
            Motm = s.Motm,
            OwnGoal = s.OwnGoal,
            YellowCard = s.YellowCard,
            RedCard = s.RedCard
        };

        /// <summary>
        /// The name shown next to a team in the table: the player's name for a
        /// player account, the club's manager for a manager. Never the email
        /// address, which other people have no business seeing.
        /// </summary>
        private async Task<Dictionary<string, string>> ManagerNamesAsync(IEnumerable<string> userIds)
        {
            var ids = userIds.Distinct().ToList();
            var users = await _db.Users.AsNoTracking()
                .Where(u => ids.Contains(u.Id))
                .Select(u => new
                {
                    u.Id,
                    PlayerName = u.Player != null ? u.Player.Name : null,
                    TeamName = u.Team != null ? u.Team.Name : null,
                    ManagerName = u.Team != null ? u.Team.ManagerName : null
                })
                .ToListAsync();

            return users.ToDictionary(u => u.Id, u =>
                u.PlayerName
                ?? (!string.IsNullOrWhiteSpace(u.ManagerName) ? u.ManagerName
                : u.TeamName != null ? $"{u.TeamName} manager"
                : "League member"));
        }
    }
}
