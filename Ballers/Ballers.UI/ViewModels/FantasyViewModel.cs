using Ballers.Services;
using Ballers.Shared;
using Ballers.UI.Infrastructure;

namespace Ballers.ViewModels
{
    /// <summary>
    /// The fantasy page: building a team for the first time, and after that
    /// transfers, captain and chips for the next deadline. The API has the
    /// final say on every rule; the same rules are checked here so the page can
    /// grey out a pick that won't fit before anyone presses save.
    /// </summary>
    public class FantasyViewModel : ViewModelBase
    {
        private readonly FantasyService _fantasy;

        public FantasyViewModel(FantasyService fantasy) => _fantasy = fantasy;

        // Positions on a squad: the most of each, and the fewest a team needs.
        public static readonly IReadOnlyList<(string Pos, string Name, int Min, int Max)> Positions = new[]
        {
            ("GK", "Goalkeepers", 1, 1),
            ("DEF", "Defenders", 3, 5),
            ("MID", "Midfielders", 2, 5),
            ("FWD", "Forwards", 1, 3)
        };

        public bool Loading { get; private set; } = true;
        public bool Saving { get; private set; }
        public bool CanPlay { get; private set; }

        public FantasyRulesDto? Rules { get; private set; }
        public List<FantasyPlayerDto> Players { get; private set; } = new();
        public MyFantasyTeamDto? Team { get; private set; }

        // The squad being edited.
        public List<int> Selected { get; private set; } = new();
        public int? CaptainId { get; set; }
        public string? Chip { get; private set; }
        public string TeamName { get; set; } = "";

        // The player list's filters.
        public string PositionFilter { get; set; } = "";
        public int? ClubFilter { get; set; }
        public string Search { get; set; } = "";
        public string Sort { get; set; } = "price";

        public bool IsNew => Team == null;
        public int SquadSize => Rules?.SquadSize ?? 11;
        public int MaxPerClub => Rules?.MaxPerClub ?? 4;

        public async Task InitializeAsync(bool canPlay)
        {
            CanPlay = canPlay;
            Loading = true;

            var rules = _fantasy.GetRules();
            var players = _fantasy.GetPlayers();
            Rules = await rules;
            Players = await players;
            if (canPlay) Team = await _fantasy.GetMyTeam();
            ResetSelection();

            Loading = false;
            NotifyChanged();
        }

        /// <summary>Back to the squad as saved, dropping unsaved changes.</summary>
        public void ResetSelection()
        {
            Selected = Team?.Picks.Select(p => p.PlayerId).ToList() ?? new();
            CaptainId = Team?.Picks.FirstOrDefault(p => p.IsCaptain)?.PlayerId;
            Chip = Team?.PendingChip;
        }

        private Dictionary<int, FantasyPlayerDto>? _byId;
        private Dictionary<int, FantasyPlayerDto> ById => _byId ??= Players.ToDictionary(p => p.PlayerId);

        /// <summary>
        /// A player in the squad. A player who has left the league is no longer
        /// in the pick list, so their details come from the saved team instead.
        /// </summary>
        public FantasyPlayerDto? Find(int id)
        {
            if (ById.TryGetValue(id, out var p)) return p;
            var pick = Team?.Picks.FirstOrDefault(x => x.PlayerId == id);
            return pick == null ? null : new FantasyPlayerDto
            {
                PlayerId = pick.PlayerId, Name = pick.Name, Number = pick.Number, Position = pick.Position,
                TeamId = pick.TeamId, TeamName = pick.TeamName, Price = pick.Price, ImageUrl = pick.ImageUrl
            };
        }

        public List<FantasyPlayerDto> SelectedPlayers
            => Selected.Select(Find).Where(p => p != null).Select(p => p!).ToList();

        public int CountOf(string pos) => SelectedPlayers.Count(p => p.Position == pos);
        public int FromClub(int teamId) => SelectedPlayers.Count(p => p.TeamId == teamId);

        public string Formation => $"{CountOf("DEF")}-{CountOf("MID")}-{CountOf("FWD")}";

        // The shirt selected on the pitch, for captain and remove.
        public int? FocusedId { get; set; }

        /// <summary>
        /// Ghost shirts for the places still to fill: first what every team
        /// needs, then towards a 4-4-2, then wherever there is room.
        /// </summary>
        public Dictionary<string, int> EmptySlots
        {
            get
            {
                var slots = Positions.ToDictionary(x => x.Pos, x => Math.Max(0, x.Min - CountOf(x.Pos)));
                var spare = SquadSize - Selected.Count - slots.Values.Sum();
                foreach (var (pos, target) in new[] { ("DEF", 4), ("MID", 4), ("FWD", 2), ("DEF", 5), ("MID", 5), ("FWD", 3) })
                {
                    while (spare > 0 && CountOf(pos) + slots[pos] < target)
                    {
                        slots[pos]++;
                        spare--;
                    }
                }
                return slots;
            }
        }

        // ── Money and transfers ──

        private IEnumerable<int> SavedIds => Team?.Picks.Select(p => p.PlayerId) ?? Enumerable.Empty<int>();
        public List<int> Ins => Selected.Except(SavedIds).ToList();
        public List<int> Outs => SavedIds.Except(Selected).ToList();

        /// <summary>Building from scratch, or still before the team's first deadline: no transfer counting.</summary>
        public bool Unlimited => IsNew || Team!.UnlimitedTransfers;

        public decimal Budget => Rules?.Budget ?? 100m;

        public decimal MoneyLeft
        {
            get
            {
                if (Unlimited) return Budget - SelectedPlayers.Sum(p => p.Price);
                var team = Team!;
                return team.Bank
                    + Outs.Sum(id => team.Picks.FirstOrDefault(p => p.PlayerId == id)?.Price ?? 0m)
                    - Ins.Sum(id => Find(id)?.Price ?? 0m);
            }
        }

        public int TransfersThisWeek => Unlimited ? 0 : (Team!.PendingTransfers + Ins.Count);

        public int TransferCost
        {
            get
            {
                if (Unlimited || Chip == "wildcard") return 0;
                return Math.Max(0, TransfersThisWeek - Team!.FreeTransfers) * (Rules?.TransferPenalty ?? 4);
            }
        }

        public bool HasChanges => IsNew
            || Ins.Count > 0
            || CaptainId != Team!.Picks.FirstOrDefault(p => p.IsCaptain)?.PlayerId
            || Chip != Team.PendingChip;

        // ── Picking ──

        /// <summary>Why this player can't go in, or null if they can.</summary>
        public string? WhyNot(FantasyPlayerDto p)
        {
            if (Selected.Contains(p.PlayerId)) return "Already in your team";
            if (Selected.Count >= SquadSize) return "Your team is full";

            var (_, name, _, max) = Positions.First(x => x.Pos == p.Position);
            if (CountOf(p.Position) >= max) return $"No room for more {name.ToLowerInvariant()}";
            if (FromClub(p.TeamId) >= MaxPerClub) return $"Already {MaxPerClub} from {p.TeamName}";
            if (p.Price > MoneyLeft) return "Not enough money left";

            // Would the places left still fit the positions a team needs?
            var after = Selected.Count + 1;
            var stillNeeded = Positions.Sum(x => Math.Max(0, x.Min - CountOf(x.Pos) - (x.Pos == p.Position ? 1 : 0)));
            if (stillNeeded > SquadSize - after) return "You need those places for other positions";
            return null;
        }

        public void Add(FantasyPlayerDto p)
        {
            if (WhyNot(p) != null) return;
            Selected.Add(p.PlayerId);
            CaptainId ??= p.PlayerId;
        }

        public void Remove(int playerId)
        {
            Selected.Remove(playerId);
            if (CaptainId == playerId) CaptainId = Selected.Count > 0 ? Selected[0] : null;
        }

        public void MakeCaptain(int playerId)
        {
            if (Selected.Contains(playerId)) CaptainId = playerId;
        }

        public bool WildcardAvailable => Team?.WildcardAvailable == true || Team?.PendingChip == "wildcard";
        public bool TripleCaptainAvailable => Team?.TripleCaptainAvailable == true || Team?.PendingChip == "triple-captain";

        /// <summary>Plays a chip, or takes it back. One chip a week.</summary>
        public void ToggleChip(string chip) => Chip = Chip == chip ? null : chip;

        /// <summary>What is stopping the squad being saved, or null when it can be.</summary>
        public string? Problem
        {
            get
            {
                if (IsNew && string.IsNullOrWhiteSpace(TeamName)) return "Give your team a name.";
                if (Selected.Count < SquadSize) return $"Pick {SquadSize - Selected.Count} more player{(SquadSize - Selected.Count == 1 ? "" : "s")}.";
                foreach (var (pos, name, min, max) in Positions)
                {
                    var n = CountOf(pos);
                    if (n < min || n > max) return min == max ? $"Pick exactly {min} {name.ToLowerInvariant()[..^1]}." : $"Pick {min} to {max} {name.ToLowerInvariant()}.";
                }
                if (MoneyLeft < 0) return $"You're £{-MoneyLeft:0.0}m over budget.";
                if (CaptainId == null || !Selected.Contains(CaptainId.Value)) return "Choose a captain.";
                if (Rules?.NextGameweek == null) return "There are no more deadlines this season.";
                return null;
            }
        }

        // ── The list ──

        public IEnumerable<(int Id, string Name)> Clubs
            => Players.GroupBy(p => p.TeamId).Select(g => (g.Key, g.First().TeamName)).OrderBy(c => c.Item2);

        public IEnumerable<FantasyPlayerDto> Filtered
        {
            get
            {
                var q = Players.AsEnumerable();
                if (PositionFilter != "") q = q.Where(p => p.Position == PositionFilter);
                if (ClubFilter is int club) q = q.Where(p => p.TeamId == club);
                if (!string.IsNullOrWhiteSpace(Search))
                    q = q.Where(p => p.Name.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase)
                        || p.TeamName.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase));
                return Sort switch
                {
                    "points" => q.OrderByDescending(p => p.TotalPoints).ThenByDescending(p => p.Price),
                    "form" => q.OrderByDescending(p => p.Form).ThenByDescending(p => p.Price),
                    "cheap" => q.OrderBy(p => p.Price).ThenByDescending(p => p.TotalPoints),
                    _ => q.OrderByDescending(p => p.Price).ThenByDescending(p => p.TotalPoints)
                };
            }
        }

        // ── Saving ──

        public async Task SaveAsync()
        {
            if (Problem is { } problem)
            {
                await ShowToast(problem, success: false);
                return;
            }

            Saving = true;
            NotifyChanged();
            try
            {
                Team = IsNew
                    ? await _fantasy.CreateTeam(new CreateFantasyTeamRequest
                    {
                        Name = TeamName.Trim(), PlayerIds = Selected.ToList(), CaptainId = CaptainId!.Value
                    })
                    : await _fantasy.SaveTeam(new SaveFantasyTeamRequest
                    {
                        PlayerIds = Selected.ToList(), CaptainId = CaptainId!.Value, Chip = Chip
                    });
                ResetSelection();
                Saving = false;
                await ShowToast("Team saved. Good luck!");
            }
            catch (ApiException ex)
            {
                Saving = false;
                await ShowToast(ex.Message, success: false);
            }
        }
    }
}
