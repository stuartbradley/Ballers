using Ballers.API.Data;
using Ballers.API.Models;
using Ballers.API.Services;
using Ballers.Shared;
using Ballers.Tests.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Ballers.Tests
{
    public class FantasyServiceTests
    {
        // Week 1 kicks off at Monday 19:00, so it locks at 18:00. Week 2 a week
        // later, week 3 a week after that.
        private static readonly DateTime Week1 = new(2026, 1, 5, 19, 0, 0);
        private static readonly DateTime BeforeWeek1 = Week1.AddDays(-1);
        private static readonly DateTime AfterWeek1 = Week1.AddHours(4);
        private static readonly DateTime AfterWeek2 = Week1.AddDays(7).AddHours(4);

        private const string Me = "user-me";
        private const string Rival = "user-rival";

        /// <summary>
        /// Three clubs of twelve: player id is club * 100 + slot, where slot 0
        /// is the keeper, 1-4 defenders, 5-8 midfielders, 9-11 forwards. Club 1
        /// plays club 2 in week 1, club 2 plays club 3 in week 2, club 1 plays
        /// club 3 in week 3.
        /// </summary>
        private static async Task<ApplicationDbContext> Seed(string name)
        {
            var db = DbContextFactory.Create(name);
            db.Seasons.Add(new Season { Id = 1, SeasonNumber = 1, IsActive = true, StartDate = Week1.AddDays(-7), EndDate = Week1.AddDays(60) });

            for (var club = 1; club <= 3; club++)
            {
                db.Teams.Add(new Team { Id = club, Name = $"Club {club}" });
                for (var slot = 0; slot < 12; slot++)
                {
                    var pos = slot == 0 ? "GK" : slot <= 4 ? "DEF" : slot <= 8 ? "MID" : "FWD";
                    db.Players.Add(new Player { Id = club * 100 + slot, Name = $"P{club * 100 + slot}", Number = slot + 1, TeamId = club, Position = pos });
                }
            }

            db.Fixtures.AddRange(
                Fixture(1, 1, home: 1, away: 2, Week1),
                Fixture(2, 2, home: 2, away: 3, Week1.AddDays(7)),
                Fixture(3, 3, home: 1, away: 3, Week1.AddDays(14)));

            db.Users.AddRange(
                new ApplicationUser { Id = Me, UserName = "me@example.com", PlayerId = 105 },
                new ApplicationUser { Id = Rival, UserName = "rival@example.com", TeamId = 2 });

            await db.SaveChangesAsync();
            return db;
        }

        private static Fixture Fixture(int id, int week, int home, int away, DateTime kickoff) => new()
        {
            Id = id, SeasonId = 1, MatchNumber = week, HomeTeamId = home, AwayTeamId = away,
            Kickoff = kickoff, WindowStart = kickoff.Date, WindowEnd = kickoff.Date.AddDays(1)
        };

        // A 4-4-2: four from club 1, four from club 2, three from club 3. At
        // base prices it costs £53.5m.
        private static readonly List<int> Squad = new() { 100, 101, 102, 105, 201, 202, 205, 209, 305, 306, 309 };
        private const int Captain = 105;

        private static CreateFantasyTeamRequest Create(List<int>? squad = null, int captain = Captain)
            => new() { Name = "Tower Ballers", PlayerIds = squad ?? Squad, CaptainId = captain };

        private static SaveFantasyTeamRequest Save(List<int> squad, int captain = Captain, string? chip = null)
            => new() { PlayerIds = squad, CaptainId = captain, Chip = chip };

        /// <summary>Club 1 beat club 2 2-0 in week 1; 105 scored both.</summary>
        private static async Task PlayWeek1(ApplicationDbContext db)
        {
            var f = await db.Fixtures.FindAsync(1);
            f!.IsPlayed = true;
            f.HomeStatsSubmitted = f.AwayStatsSubmitted = true;
            f.HomeScore = 2;
            f.AwayScore = 0;
            foreach (var id in new[] { 100, 101, 102, 105, 201, 202, 205, 209 })
                db.FixturePlayers.Add(new FixturePlayer { FixtureId = 1, PlayerId = id });
            db.FixturePlayerStats.Add(new FixturePlayerStat { FixtureId = 1, PlayerId = 105, Goals = 2 });
            await db.SaveChangesAsync();
        }

        private static List<int> Swap(List<int> squad, int outId, int inId)
            => squad.Select(id => id == outId ? inId : id).ToList();

        // ── Building a team ──

        [Fact]
        public async Task Creating_a_team_spends_from_the_budget_and_starts_at_the_next_gameweek()
        {
            using var db = await Seed(nameof(Creating_a_team_spends_from_the_budget_and_starts_at_the_next_gameweek));
            var svc = new FantasyService(db);

            var result = await svc.CreateTeamAsync(Me, Create(), BeforeWeek1);

            Assert.True(result.Succeeded, result.Result.Error);
            var team = result.Value!;
            Assert.Equal(46.5m, team.Bank);
            Assert.Equal(53.5m, team.TeamValue);
            Assert.Equal(1, team.NextGameweek);
            Assert.True(team.UnlimitedTransfers);
            Assert.Equal("4-4-2", team.Formation);
            Assert.Equal(11, team.Picks.Count);
            Assert.Single(team.Picks, p => p.IsCaptain && p.PlayerId == Captain);
        }

        [Fact]
        public async Task A_team_over_budget_is_refused()
        {
            using var db = await Seed(nameof(A_team_over_budget_is_refused));
            db.FantasySettings.Add(new FantasySettings { Budget = 50m });
            await db.SaveChangesAsync();

            var result = await new FantasyService(db).CreateTeamAsync(Me, Create(), BeforeWeek1);

            Assert.False(result.Succeeded);
            Assert.Contains("budget", result.Result.Error);
        }

        [Fact]
        public async Task Five_from_one_club_is_refused()
        {
            using var db = await Seed(nameof(Five_from_one_club_is_refused));
            var squad = Swap(Squad, 309, 109);   // a fifth from club 1

            var result = await new FantasyService(db).CreateTeamAsync(Me, Create(squad), BeforeWeek1);

            Assert.False(result.Succeeded);
            Assert.Equal("No more than 4 players from one club.", result.Result.Error);
        }

        [Fact]
        public async Task One_team_per_account()
        {
            using var db = await Seed(nameof(One_team_per_account));
            var svc = new FantasyService(db);
            await svc.CreateTeamAsync(Me, Create(), BeforeWeek1);

            var again = await svc.CreateTeamAsync(Me, Create(), BeforeWeek1);

            Assert.Equal(OutcomeStatus.Conflict, again.Result.Status);
        }

        [Fact]
        public async Task An_inactive_player_cannot_be_picked()
        {
            using var db = await Seed(nameof(An_inactive_player_cannot_be_picked));
            (await db.Players.FindAsync(309))!.IsActive = false;
            await db.SaveChangesAsync();

            var result = await new FantasyService(db).CreateTeamAsync(Me, Create(), BeforeWeek1);

            Assert.False(result.Succeeded);
        }

        // ── Transfers ──

        [Fact]
        public async Task Before_the_first_deadline_changes_are_free()
        {
            using var db = await Seed(nameof(Before_the_first_deadline_changes_are_free));
            var svc = new FantasyService(db);
            await svc.CreateTeamAsync(Me, Create(), BeforeWeek1);

            var changed = Swap(Swap(Squad, 209, 210), 309, 310);
            var result = await svc.SaveTeamAsync(Me, Save(changed), BeforeWeek1);

            Assert.True(result.Succeeded, result.Result.Error);
            Assert.Equal(0, result.Value!.PendingTransfers);
            Assert.Equal(0, result.Value.PendingTransferCost);
        }

        [Fact]
        public async Task After_the_first_deadline_extra_transfers_cost_four_each()
        {
            using var db = await Seed(nameof(After_the_first_deadline_extra_transfers_cost_four_each));
            var svc = new FantasyService(db);
            await svc.CreateTeamAsync(Me, Create(), BeforeWeek1);

            var changed = Swap(Swap(Squad, 209, 210), 309, 310);
            var result = await svc.SaveTeamAsync(Me, Save(changed), AfterWeek1);

            Assert.True(result.Succeeded, result.Result.Error);
            Assert.False(result.Value!.UnlimitedTransfers);
            Assert.Equal(1, result.Value.FreeTransfers);
            Assert.Equal(2, result.Value.PendingTransfers);
            Assert.Equal(4, result.Value.PendingTransferCost);
        }

        [Fact]
        public async Task Transfer_cost_comes_off_the_gameweek_it_locks_into()
        {
            using var db = await Seed(nameof(Transfer_cost_comes_off_the_gameweek_it_locks_into));
            var svc = new FantasyService(db);
            await svc.CreateTeamAsync(Me, Create(), BeforeWeek1);
            await svc.SaveTeamAsync(Me, Save(Swap(Swap(Squad, 209, 210), 309, 310)), AfterWeek1);

            var team = await svc.GetMyTeamAsync(Me, AfterWeek2);

            var week2 = Assert.Single(team!.History, h => h.Gameweek == 2);
            Assert.Equal(4, week2.TransferCost);
            Assert.Equal(1, team.FreeTransfers);
        }

        [Fact]
        public async Task Wildcard_makes_the_week_free_and_is_then_used_up()
        {
            using var db = await Seed(nameof(Wildcard_makes_the_week_free_and_is_then_used_up));
            var svc = new FantasyService(db);
            await svc.CreateTeamAsync(Me, Create(), BeforeWeek1);

            var changed = Swap(Swap(Swap(Squad, 209, 210), 309, 310), 305, 307);
            var saved = await svc.SaveTeamAsync(Me, Save(changed, chip: FantasyRules.Wildcard), AfterWeek1);
            Assert.True(saved.Succeeded, saved.Result.Error);
            Assert.Equal(0, saved.Value!.PendingTransferCost);

            var team = await svc.GetMyTeamAsync(Me, AfterWeek2);
            Assert.Equal(0, team!.History.Single(h => h.Gameweek == 2).TransferCost);
            // Week 2 of three is in the first half; week 3 brings the second-half wildcard.
            var stored = await db.FantasyTeams.SingleAsync();
            Assert.True(stored.WildcardFirstHalfUsed);
            Assert.False(stored.WildcardSecondHalfUsed);
            Assert.True(team.WildcardAvailable);
        }

        [Fact]
        public async Task Chips_cannot_be_played_in_the_first_gameweek()
        {
            using var db = await Seed(nameof(Chips_cannot_be_played_in_the_first_gameweek));
            var svc = new FantasyService(db);
            await svc.CreateTeamAsync(Me, Create(), BeforeWeek1);

            var result = await svc.SaveTeamAsync(Me, Save(Squad, chip: FantasyRules.TripleCaptain), BeforeWeek1);

            Assert.False(result.Succeeded);
        }

        [Fact]
        public async Task Selling_and_buying_moves_money_through_the_bank()
        {
            using var db = await Seed(nameof(Selling_and_buying_moves_money_through_the_bank));
            var svc = new FantasyService(db);
            await svc.CreateTeamAsync(Me, Create(), BeforeWeek1);

            // Sell a £4.5m defender, buy a £5.5m forward: 3-4-3.
            var result = await svc.SaveTeamAsync(Me, Save(Swap(Squad, 202, 310)), AfterWeek1);

            Assert.True(result.Succeeded, result.Result.Error);
            Assert.Equal(45.5m, result.Value!.Bank);
            Assert.Equal("3-4-3", result.Value.Formation);
        }

        // ── Points ──

        [Fact]
        public async Task Points_come_from_the_stats_with_the_captain_doubled()
        {
            using var db = await Seed(nameof(Points_come_from_the_stats_with_the_captain_doubled));
            var svc = new FantasyService(db);
            await svc.CreateTeamAsync(Me, Create(), BeforeWeek1);
            await PlayWeek1(db);

            var team = await svc.GetMyTeamAsync(Me, AfterWeek1);

            // Club 1 kept a clean sheet: keeper 6, two defenders 6 each, and 105
            // (MID) 2 + two goals at 5 + clean sheet 1 = 13, doubled to 26. Club
            // 2 let in two: defenders 2 - 1 = 1 each, midfielder and forward 2.
            // Club 3 hasn't played.
            Assert.Equal(6 + 6 + 6 + 26 + 1 + 1 + 2 + 2, team!.TotalPoints);
            Assert.Equal(1, team.Rank);
        }

        [Fact]
        public async Task Changing_the_squad_after_a_deadline_leaves_that_gameweek_alone()
        {
            using var db = await Seed(nameof(Changing_the_squad_after_a_deadline_leaves_that_gameweek_alone));
            var svc = new FantasyService(db);
            await svc.CreateTeamAsync(Me, Create(), BeforeWeek1);
            await PlayWeek1(db);

            var before = (await svc.GetMyTeamAsync(Me, AfterWeek1))!.TotalPoints;
            // Sell the captain who scored twice, and captain someone else.
            await svc.SaveTeamAsync(Me, Save(Swap(Squad, 105, 106), captain: 100), AfterWeek1);
            var after = (await svc.GetMyTeamAsync(Me, AfterWeek1))!.TotalPoints;

            Assert.Equal(before, after);
        }

        [Fact]
        public async Task Triple_captain_triples()
        {
            using var db = await Seed(nameof(Triple_captain_triples));
            var svc = new FantasyService(db);
            await svc.CreateTeamAsync(Me, Create(), BeforeWeek1);

            // Week 2: club 2 beat club 3 1-0, 209 (FWD) scoring. Captain 209 on a triple captain.
            await svc.SaveTeamAsync(Me, Save(Squad, captain: 209, chip: FantasyRules.TripleCaptain), AfterWeek1);
            var f = await db.Fixtures.FindAsync(2);
            f!.IsPlayed = true;
            f.HomeScore = 1;
            db.FixturePlayers.Add(new FixturePlayer { FixtureId = 2, PlayerId = 209 });
            db.FixturePlayerStats.Add(new FixturePlayerStat { FixtureId = 2, PlayerId = 209, Goals = 1 });
            await db.SaveChangesAsync();

            var view = await svc.GetTeamViewAsync((await db.FantasyTeams.SingleAsync()).Id, 2, AfterWeek2);

            Assert.Equal(FantasyRules.TripleCaptain, view!.Chip);
            Assert.Equal((2 + 4) * 3, view.Picks.Single(p => p.PlayerId == 209).Points);
        }

        // ── Seeing other teams ──

        [Fact]
        public async Task Nobody_sees_a_team_before_its_first_deadline()
        {
            using var db = await Seed(nameof(Nobody_sees_a_team_before_its_first_deadline));
            var svc = new FantasyService(db);
            var created = await svc.CreateTeamAsync(Me, Create(), BeforeWeek1);

            Assert.Null(await svc.GetTeamViewAsync(created.Value!.Id, null, BeforeWeek1));
            Assert.NotNull(await svc.GetTeamViewAsync(created.Value.Id, null, AfterWeek1));
        }

        [Fact]
        public async Task Table_ranks_teams_and_names_managers_without_emails()
        {
            using var db = await Seed(nameof(Table_ranks_teams_and_names_managers_without_emails));
            var svc = new FantasyService(db);
            await svc.CreateTeamAsync(Me, Create(), BeforeWeek1);
            // The rival leaves out the captain who scores.
            await svc.CreateTeamAsync(Rival, new CreateFantasyTeamRequest
            {
                Name = "Pier Pressure", PlayerIds = Swap(Squad, 105, 106), CaptainId = 100
            }, BeforeWeek1);
            await PlayWeek1(db);

            var table = await svc.GetTableAsync(Me, AfterWeek1);

            Assert.Equal(new[] { "Tower Ballers", "Pier Pressure" }, table.Rows.Select(r => r.TeamName));
            Assert.Equal("P105", table.Rows[0].ManagerName);
            Assert.Equal("Club 2 manager", table.Rows[1].ManagerName);
            Assert.True(table.Rows[0].IsMine);
            Assert.DoesNotContain(table.Rows, r => r.ManagerName.Contains('@'));
            Assert.Equal("Tower Ballers", Assert.Single(table.GameweekWinners).TeamName);
        }

        [Fact]
        public async Task Joining_late_starts_from_the_next_gameweek()
        {
            using var db = await Seed(nameof(Joining_late_starts_from_the_next_gameweek));
            await PlayWeek1(db);
            var svc = new FantasyService(db);

            var team = (await svc.CreateTeamAsync(Me, Create(), AfterWeek1)).Value!;

            Assert.Equal(2, team.NextGameweek);
            Assert.True(team.UnlimitedTransfers);
            Assert.Equal(0, team.TotalPoints);
            Assert.Null(team.Rank);
        }
    }
}
