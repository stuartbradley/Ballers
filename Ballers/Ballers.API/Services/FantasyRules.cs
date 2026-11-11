using Ballers.API.Models;

namespace Ballers.API.Services
{
    /// <summary>
    /// The fantasy game's rules, with no database in sight: what a gameweek is,
    /// what a player scores, what a player costs, and what makes a legal squad.
    /// <see cref="FantasyService"/> loads the data and applies these.
    /// </summary>
    public static class FantasyRules
    {
        public const int SquadSize = 11;

        public const string Wildcard = "wildcard";
        public const string TripleCaptain = "triple-captain";

        public const decimal MinPrice = 4.0m;
        public const decimal MaxPrice = 12.0m;

        // ── Gameweeks ────────────────────────────────────────────────────

        /// <summary>
        /// A fixture as the gameweek builder needs it. Window is the start of
        /// the round's playing window, which every league game in a round shares.
        /// </summary>
        public sealed record FixtureSlot(int Id, DateTime Window, bool IsKnockout, string? KnockoutRound,
            DateTime Start, DateTime End);

        public sealed record Gameweek(int Number, DateTime Deadline, DateTime Start, DateTime End, IReadOnlyList<int> FixtureIds);

        /// <summary>
        /// Each round of league games, the games sharing a playing window, is a
        /// gameweek, numbered in order. (Rounds go by window rather than match
        /// number: generated and imported fixtures number by round, but the
        /// debug seeder numbers every game.) A knockout game counts in the
        /// round it falls inside; one that falls after every round (the usual
        /// end-of-season cup) gets a gameweek of its own per cup round,
        /// numbered on from the last league round, so a cup game added later
        /// cannot renumber one that has already been played. Each gameweek
        /// locks a set time before its first game.
        /// </summary>
        public static IReadOnlyList<Gameweek> BuildGameweeks(IEnumerable<FixtureSlot> fixtures, int deadlineMinutesBefore)
        {
            var all = fixtures.ToList();
            var league = all.Where(f => !f.IsKnockout)
                .GroupBy(f => f.Window.Date)
                .OrderBy(g => g.Key)
                .Select((g, i) => (Number: i + 1, Fixtures: g.ToList()))
                .ToList();

            var weeks = league.ToDictionary(w => w.Number, w => w.Fixtures);
            var spare = new List<FixtureSlot>();

            foreach (var ko in all.Where(f => f.IsKnockout))
            {
                // The league week whose games span this one's start.
                var home = league.LastOrDefault(w =>
                    w.Fixtures.Min(f => f.Start) <= ko.Start && ko.Start <= w.Fixtures.Max(f => f.End));
                if (home.Fixtures != null) weeks[home.Number].Add(ko);
                else spare.Add(ko);
            }

            var next = league.Count == 0 ? 1 : league.Max(w => w.Number) + 1;
            foreach (var round in spare.GroupBy(f => f.KnockoutRound ?? "").OrderBy(g => g.Min(f => f.Start)))
                weeks[next++] = round.ToList();

            return weeks.OrderBy(w => w.Key).Select(w =>
            {
                var start = w.Value.Min(f => f.Start);
                return new Gameweek(w.Key, start.AddMinutes(-deadlineMinutesBefore), start,
                    w.Value.Max(f => f.End), w.Value.Select(f => f.Id).ToList());
            }).ToList();
        }

        /// <summary>The next gameweek to lock, or null when the season has none left.</summary>
        public static Gameweek? Next(IReadOnlyList<Gameweek> gameweeks, DateTime now)
            => gameweeks.FirstOrDefault(g => g.Deadline > now);

        /// <summary>The gameweek that locked most recently, or null before the first deadline.</summary>
        public static Gameweek? Current(IReadOnlyList<Gameweek> gameweeks, DateTime now)
            => gameweeks.LastOrDefault(g => g.Deadline <= now);

        /// <summary>Wildcards come one per half; the first half runs to the middle gameweek.</summary>
        public static bool IsFirstHalf(int gameweek, IReadOnlyList<Gameweek> gameweeks)
            => gameweeks.Count == 0 || gameweek <= gameweeks[(gameweeks.Count - 1) / 2].Number;

        // ── Scoring ──────────────────────────────────────────────────────

        /// <summary>One player's part in one finished game.</summary>
        public sealed record MatchLine(int Goals, int OwnGoals, int Assists, bool Yellow, bool Red, bool Motm, int Conceded);

        /// <summary>
        /// Points for one game a player was in the matchday squad for. A clean
        /// sheet is the player's side conceding nothing.
        /// </summary>
        public static int Score(string position, MatchLine m, FantasySettings s)
        {
            var pos = (position ?? "").ToUpperInvariant();
            var points = s.Appearance;

            points += m.Goals * pos switch
            {
                "GK" => s.GoalGk,
                "DEF" => s.GoalDef,
                "MID" => s.GoalMid,
                _ => s.GoalFwd
            };
            points += m.Assists * s.Assist;

            if (m.Conceded == 0)
            {
                points += pos switch
                {
                    "GK" => s.CleanSheetGk,
                    "DEF" => s.CleanSheetDef,
                    "MID" => s.CleanSheetMid,
                    _ => 0
                };
            }
            else if ((pos == "GK" || pos == "DEF") && s.ConcededPerPointLost > 0)
            {
                points -= m.Conceded / s.ConcededPerPointLost;
            }

            if (m.Motm) points += s.Motm;
            points += m.OwnGoals * s.OwnGoal;
            if (m.Yellow) points += s.YellowCard;
            if (m.Red) points += s.RedCard;
            return points;
        }

        /// <summary>How many times the captain's points count, with the chip played.</summary>
        public static int CaptainMultiplier(string? chip) => chip == TripleCaptain ? 3 : 2;

        // ── Prices ───────────────────────────────────────────────────────

        public const int FormGames = 5;

        /// <summary>
        /// A base by position, plus up to £5.0m for form (fantasy points per game
        /// over the last few games), plus up to £2.0m for the player's card
        /// rating if they have a card. Rounded to the nearest £0.5m and kept
        /// between £4.0m and £12.0m. Before a player has played, the base and
        /// their card are all there is.
        /// </summary>
        /// <param name="recentPoints">Fantasy points in each game played, most recent last.</param>
        public static decimal Price(string position, int? cardOverall, IReadOnlyList<int> recentPoints)
        {
            var price = (position ?? "").ToUpperInvariant() switch
            {
                "MID" => 5.0m,
                "FWD" => 5.5m,
                _ => 4.5m
            };

            var form = recentPoints.TakeLast(FormGames).ToList();
            if (form.Count > 0)
                price += Math.Clamp((decimal)form.Average(), 0m, 10m) * 0.5m;

            if (cardOverall is int overall)
                price += Math.Min(Math.Max(overall, 0), 50) / 50m * 2.0m;

            price = Math.Round(price * 2, MidpointRounding.AwayFromZero) / 2;
            return Math.Clamp(price, MinPrice, MaxPrice);
        }

        // ── Squads ───────────────────────────────────────────────────────

        public sealed record SquadPlayer(int PlayerId, string Position, int TeamId);

        /// <summary>
        /// Eleven different players in a formation that could take the field:
        /// one goalkeeper, three to five defenders, two to five midfielders and
        /// one to three forwards; no more than the set number from one club; and
        /// a captain from among them. Returns what is wrong, or null.
        /// </summary>
        public static string? CheckSquad(IReadOnlyList<SquadPlayer> squad, int captainId, int maxPerClub)
        {
            if (squad.Count != SquadSize || squad.Select(p => p.PlayerId).Distinct().Count() != SquadSize)
                return $"Pick {SquadSize} different players.";

            int Count(string pos) => squad.Count(p => string.Equals(p.Position, pos, StringComparison.OrdinalIgnoreCase));
            var gk = Count("GK");
            var def = Count("DEF");
            var mid = Count("MID");
            var fwd = Count("FWD");

            if (gk != 1) return "Pick exactly one goalkeeper.";
            if (def is < 3 or > 5) return "Pick between three and five defenders.";
            if (mid is < 2 or > 5) return "Pick between two and five midfielders.";
            if (fwd is < 1 or > 3) return "Pick between one and three forwards.";

            var crowded = squad.GroupBy(p => p.TeamId).FirstOrDefault(g => g.Count() > maxPerClub);
            if (crowded != null) return $"No more than {maxPerClub} players from one club.";

            if (!squad.Any(p => p.PlayerId == captainId)) return "Your captain has to be in your team.";
            return null;
        }

        /// <summary>The formation as people say it, defenders first: "4-4-2".</summary>
        public static string Formation(IEnumerable<string> positions)
        {
            var list = positions.Select(p => (p ?? "").ToUpperInvariant()).ToList();
            return $"{list.Count(p => p == "DEF")}-{list.Count(p => p == "MID")}-{list.Count(p => p == "FWD")}";
        }

        // ── Transfers ────────────────────────────────────────────────────

        /// <summary>
        /// What a gameweek's transfers cost, and the free transfers left for the
        /// one after. A team's first gameweek is free (the squad is still being
        /// built), as is a wildcard week; otherwise each transfer past the free
        /// ones costs points. One free transfer is added each week, up to the
        /// most that can be saved.
        /// </summary>
        public static (int Cost, int FreeAfter) SettleTransfers(int transfers, int free, bool firstGameweek,
            string? chip, FantasySettings s)
        {
            if (firstGameweek) return (0, 1);
            if (chip == Wildcard) return (0, Math.Min(s.MaxBankedTransfers, free + 1));

            var cost = Math.Max(0, transfers - free) * s.TransferPenalty;
            var left = Math.Max(0, free - transfers);
            return (cost, Math.Min(s.MaxBankedTransfers, left + 1));
        }
    }
}
