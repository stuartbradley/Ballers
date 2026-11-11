using Ballers.API.Models;
using Ballers.API.Services;
using static Ballers.API.Services.FantasyRules;

namespace Ballers.Tests
{
    public class FantasyRulesTests
    {
        private static readonly FantasySettings S = new();

        private static MatchLine Line(int goals = 0, int ownGoals = 0, int assists = 0, bool yellow = false,
            bool red = false, bool motm = false, int conceded = 1)
            => new(goals, ownGoals, assists, yellow, red, motm, conceded);

        // ── Scoring ──

        [Fact]
        public void Forward_scores_appearance_goal_assist_and_motm()
            => Assert.Equal(2 + 4 + 3 + 3, Score("FWD", Line(goals: 1, assists: 1, motm: true), S));

        [Fact]
        public void Goals_are_worth_more_the_further_back_the_scorer()
        {
            Assert.Equal(2 + 6, Score("GK", Line(goals: 1), S));
            Assert.Equal(2 + 6, Score("DEF", Line(goals: 1), S));
            Assert.Equal(2 + 5, Score("MID", Line(goals: 1), S));
            Assert.Equal(2 + 4, Score("FWD", Line(goals: 1), S));
        }

        [Fact]
        public void Clean_sheet_counts_for_keepers_defenders_and_a_little_for_midfielders()
        {
            Assert.Equal(2 + 4, Score("GK", Line(conceded: 0), S));
            Assert.Equal(2 + 4, Score("DEF", Line(conceded: 0), S));
            Assert.Equal(2 + 1, Score("MID", Line(conceded: 0), S));
            Assert.Equal(2, Score("FWD", Line(conceded: 0), S));
        }

        [Fact]
        public void Keepers_and_defenders_lose_a_point_for_every_two_conceded()
        {
            Assert.Equal(2, Score("DEF", Line(conceded: 1), S));
            Assert.Equal(1, Score("DEF", Line(conceded: 3), S));
            Assert.Equal(0, Score("GK", Line(conceded: 4), S));
            Assert.Equal(2, Score("MID", Line(conceded: 4), S));
        }

        [Fact]
        public void Cards_and_own_goals_cost_points()
        {
            Assert.Equal(2 - 1, Score("MID", Line(yellow: true), S));
            Assert.Equal(2 - 3, Score("MID", Line(red: true), S));
            Assert.Equal(2 - 2, Score("FWD", Line(ownGoals: 1), S));
        }

        [Fact]
        public void Position_is_matched_without_regard_to_case()
            => Assert.Equal(Score("DEF", Line(goals: 1), S), Score("def", Line(goals: 1), S));

        [Fact]
        public void Captain_doubles_and_triple_captain_triples()
        {
            Assert.Equal(2, CaptainMultiplier(null));
            Assert.Equal(2, CaptainMultiplier(Wildcard));
            Assert.Equal(3, CaptainMultiplier(TripleCaptain));
        }

        // ── Prices ──

        [Fact]
        public void New_player_without_card_costs_their_position_base()
        {
            Assert.Equal(4.5m, Price("GK", null, Array.Empty<int>()));
            Assert.Equal(4.5m, Price("DEF", null, Array.Empty<int>()));
            Assert.Equal(5.0m, Price("MID", null, Array.Empty<int>()));
            Assert.Equal(5.5m, Price("FWD", null, Array.Empty<int>()));
        }

        [Fact]
        public void Form_adds_half_a_million_per_point_per_game()
            // Average 4 over the games: +2.0m.
            => Assert.Equal(7.0m, Price("MID", null, new[] { 2, 6, 4 }));

        [Fact]
        public void Only_the_last_five_games_count_for_form()
            // The early 20 drops out; the last five average 2: +1.0m.
            => Assert.Equal(6.0m, Price("MID", null, new[] { 20, 2, 2, 2, 2, 2 }));

        [Fact]
        public void Card_rating_adds_up_to_two_million()
        {
            Assert.Equal(5.5m, Price("DEF", 25, Array.Empty<int>()));   // 4.5 + 1.0
            Assert.Equal(6.5m, Price("DEF", 50, Array.Empty<int>()));
            Assert.Equal(6.5m, Price("DEF", 99, Array.Empty<int>()));   // capped at +2.0
        }

        [Fact]
        public void Price_stays_between_four_and_twelve_million()
        {
            Assert.Equal(MaxPrice, Price("FWD", 99, new[] { 20, 20, 20, 20, 20 }));
            Assert.Equal(4.5m, Price("GK", null, new[] { -3, -3 }));     // bad form takes nothing off
        }

        [Fact]
        public void Price_is_rounded_to_the_nearest_half_million()
            // 5.0 + 0.5 * 1.4 = 5.7 -> 5.5.
            => Assert.Equal(5.5m, Price("MID", null, new[] { 1, 1, 1, 2, 2 }));

        // ── Squads ──

        private static List<SquadPlayer> Squad442()
        {
            var squad = new List<SquadPlayer> { new(1, "GK", 2) };
            for (var i = 0; i < 4; i++) squad.Add(new(10 + i, "DEF", i % 3 + 1));
            for (var i = 0; i < 4; i++) squad.Add(new(20 + i, "MID", i % 3 + 1));
            for (var i = 0; i < 2; i++) squad.Add(new(30 + i, "FWD", i + 2));
            return squad;
        }

        [Fact]
        public void A_four_four_two_from_three_clubs_is_fine()
            => Assert.Null(CheckSquad(Squad442(), captainId: 30, maxPerClub: 4));

        [Fact]
        public void Other_formations_are_allowed()
        {
            // 3-5-2 and 5-3-2.
            var a = Squad442();
            a[4] = new(99, "MID", 3);
            Assert.Null(CheckSquad(a, 30, 11));
            Assert.Equal("3-5-2", Formation(a.Select(p => p.Position)));

            var b = Squad442();
            b[8] = new(98, "DEF", 3);
            Assert.Null(CheckSquad(b, 30, 11));
            Assert.Equal("5-3-2", Formation(b.Select(p => p.Position)));
        }

        [Fact]
        public void Squad_must_have_eleven_different_players()
        {
            var squad = Squad442();
            squad.RemoveAt(10);
            Assert.NotNull(CheckSquad(squad, 30, 4));

            var dupes = Squad442();
            dupes[10] = dupes[9];
            Assert.NotNull(CheckSquad(dupes, 30, 4));
        }

        [Fact]
        public void Exactly_one_goalkeeper()
        {
            var squad = Squad442();
            squad[5] = new(97, "GK", 2);
            Assert.Equal("Pick exactly one goalkeeper.", CheckSquad(squad, 30, 11));
        }

        [Fact]
        public void Six_defenders_is_too_many()
        {
            var squad = Squad442();
            squad[5] = new(96, "DEF", 2);
            squad[6] = new(95, "DEF", 2);
            Assert.Equal("Pick between three and five defenders.", CheckSquad(squad, 30, 11));
        }

        [Fact]
        public void No_forward_is_not_a_team()
        {
            var squad = Squad442();
            squad[9] = new(94, "MID", 2);
            squad[10] = new(93, "DEF", 3);
            Assert.Equal("Pick between one and three forwards.", CheckSquad(squad, 20, 11));
        }

        [Fact]
        public void Too_many_from_one_club()
        {
            var squad = Squad442().Select(p => p with { TeamId = 1 }).ToList();
            Assert.Equal("No more than 4 players from one club.", CheckSquad(squad, 30, 4));
        }

        [Fact]
        public void Captain_must_be_in_the_team()
            => Assert.Equal("Your captain has to be in your team.", CheckSquad(Squad442(), 999, 4));

        // ── Gameweeks ──

        private static readonly DateTime Monday = new(2026, 1, 5, 19, 0, 0);

        private static FixtureSlot League(int id, int week, DateTime start)
            => new(id, Monday.Date.AddDays(7 * (week - 1)), false, null, start, start.AddHours(3));

        private static FixtureSlot Cup(int id, string round, DateTime start)
            => new(id, start.Date, true, round, start, start.AddHours(3));

        [Fact]
        public void League_weeks_become_gameweeks_that_lock_before_the_first_kickoff()
        {
            var gws = BuildGameweeks(new[]
            {
                League(1, 1, Monday.AddHours(1)),
                League(2, 1, Monday),
                League(3, 2, Monday.AddDays(7))
            }, 60);

            Assert.Equal(new[] { 1, 2 }, gws.Select(g => g.Number));
            Assert.Equal(Monday.AddHours(-1), gws[0].Deadline);
            Assert.Equal(new[] { 1, 2 }, gws[0].FixtureIds.OrderBy(i => i));
        }

        [Fact]
        public void Games_numbered_one_by_one_still_group_into_their_round()
        {
            // The debug seeder gives every game its own match number; the round
            // is the playing window they share.
            var window = Monday.Date;
            var gws = BuildGameweeks(new[]
            {
                new FixtureSlot(1, window, false, null, Monday, Monday.AddHours(3)),
                new FixtureSlot(2, window, false, null, Monday.AddDays(3), Monday.AddDays(3).AddHours(3)),
                new FixtureSlot(3, window.AddDays(14), false, null, Monday.AddDays(14), Monday.AddDays(14).AddHours(3))
            }, 60);

            Assert.Equal(2, gws.Count);
            Assert.Equal(new[] { 1, 2 }, gws[0].FixtureIds.OrderBy(i => i));
        }

        [Fact]
        public void A_cup_game_inside_a_league_week_counts_in_that_week()
        {
            var gws = BuildGameweeks(new[]
            {
                League(1, 1, Monday),
                League(2, 1, Monday.AddDays(2)),
                Cup(3, "Semifinal", Monday.AddDays(1))
            }, 60);

            Assert.Single(gws);
            Assert.Contains(3, gws[0].FixtureIds);
        }

        [Fact]
        public void Cup_rounds_after_the_league_get_gameweeks_of_their_own()
        {
            var gws = BuildGameweeks(new[]
            {
                League(1, 1, Monday),
                League(2, 2, Monday.AddDays(7)),
                Cup(4, "Final", Monday.AddDays(21)),
                Cup(3, "Semifinal", Monday.AddDays(14)),
                Cup(5, "Semifinal", Monday.AddDays(14))
            }, 60);

            Assert.Equal(new[] { 1, 2, 3, 4 }, gws.Select(g => g.Number));
            Assert.Equal(new[] { 3, 5 }, gws[2].FixtureIds.OrderBy(i => i));
            Assert.Equal(new[] { 4 }, gws[3].FixtureIds);
        }

        [Fact]
        public void Next_and_current_follow_the_deadlines()
        {
            var gws = BuildGameweeks(new[] { League(1, 1, Monday), League(2, 2, Monday.AddDays(7)) }, 60);

            Assert.Null(Current(gws, Monday.AddHours(-2)));
            Assert.Equal(1, Next(gws, Monday.AddHours(-2))!.Number);

            Assert.Equal(1, Current(gws, Monday)!.Number);
            Assert.Equal(2, Next(gws, Monday)!.Number);

            Assert.Null(Next(gws, Monday.AddDays(8)));
        }

        [Fact]
        public void First_half_runs_to_the_middle_gameweek()
        {
            var gws = BuildGameweeks(Enumerable.Range(1, 6).Select(w => League(w, w, Monday.AddDays(7 * w))), 60);
            Assert.True(IsFirstHalf(3, gws));
            Assert.False(IsFirstHalf(4, gws));
        }

        // ── Transfers ──

        [Fact]
        public void First_gameweek_is_free_and_leaves_one_free_transfer()
            => Assert.Equal((0, 1), SettleTransfers(9, 1, firstGameweek: true, null, S));

        [Fact]
        public void One_free_transfer_used_leaves_one_for_next_week()
            => Assert.Equal((0, 1), SettleTransfers(1, 1, false, null, S));

        [Fact]
        public void An_unused_transfer_is_saved_up_to_two()
        {
            Assert.Equal((0, 2), SettleTransfers(0, 1, false, null, S));
            Assert.Equal((0, 2), SettleTransfers(0, 2, false, null, S));
        }

        [Fact]
        public void Each_transfer_past_the_free_ones_costs_four()
            => Assert.Equal((8, 1), SettleTransfers(3, 1, false, null, S));

        [Fact]
        public void Wildcard_transfers_are_free()
            => Assert.Equal((0, 2), SettleTransfers(7, 1, false, Wildcard, S));
    }
}
