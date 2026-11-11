using System.Net;
using Ballers.Services;
using Ballers.Shared;
using Ballers.UI.Tests.Helpers;
using Ballers.ViewModels;

namespace Ballers.UI.Tests
{
    public class FantasyViewModelTests
    {
        // Three clubs of twelve: id = club * 100 + slot; slot 0 keeper, 1-4
        // defenders, 5-8 midfielders, 9-11 forwards. Base prices.
        private static List<FantasyPlayerDto> Pool() =>
            Enumerable.Range(1, 3).SelectMany(club => Enumerable.Range(0, 12).Select(slot =>
            {
                var pos = slot == 0 ? "GK" : slot <= 4 ? "DEF" : slot <= 8 ? "MID" : "FWD";
                return new FantasyPlayerDto
                {
                    PlayerId = club * 100 + slot, Name = $"P{club * 100 + slot}", Position = pos,
                    TeamId = club, TeamName = $"Club {club}",
                    Price = pos switch { "MID" => 5.0m, "FWD" => 5.5m, _ => 4.5m }
                };
            })).ToList();

        private static readonly int[] Squad = { 100, 101, 102, 105, 201, 202, 205, 209, 305, 306, 309 };

        private static FantasyRulesDto Rules() => new()
        {
            Budget = 100m, SquadSize = 11, MaxPerClub = 4, TransferPenalty = 4, NextGameweek = 2,
            NextDeadline = DateTime.Today.AddDays(2)
        };

        private static MyFantasyTeamDto SavedTeam(bool unlimited = false) => new()
        {
            Id = 1, Name = "Tower Ballers", Bank = 46.5m, FreeTransfers = 1, UnlimitedTransfers = unlimited,
            WildcardAvailable = true, TripleCaptainAvailable = true,
            Picks = Pool().Where(p => Squad.Contains(p.PlayerId)).Select(p => new FantasyPickDto
            {
                PlayerId = p.PlayerId, Name = p.Name, Position = p.Position, TeamId = p.TeamId,
                TeamName = p.TeamName, Price = p.Price, IsCaptain = p.PlayerId == 105
            }).ToList()
        };

        private static async Task<(FantasyViewModel Vm, FakeApi Api)> Build(MyFantasyTeamDto? team = null)
        {
            var api = new FakeApi()
                .Get("api/fantasy/rules", Rules())
                .Get("api/fantasy/players", Pool());
            if (team != null) api.Get("api/fantasy/my-team", team);
            else api.On(HttpMethod.Get, "api/fantasy/my-team", HttpStatusCode.NoContent);

            var vm = new FantasyViewModel(new FantasyService(api.Client)) { Delay = _ => Task.CompletedTask };
            await vm.InitializeAsync(canPlay: true);
            return (vm, api);
        }

        private static FantasyPlayerDto P(FantasyViewModel vm, int id) => vm.Players.Single(p => p.PlayerId == id);

        [Fact]
        public async Task A_new_team_starts_empty_with_the_whole_budget()
        {
            var (vm, _) = await Build();

            Assert.True(vm.IsNew);
            Assert.Empty(vm.Selected);
            Assert.Equal(100m, vm.MoneyLeft);
            Assert.Equal("Give your team a name.", vm.Problem);
        }

        [Fact]
        public async Task The_first_pick_becomes_captain()
        {
            var (vm, _) = await Build();

            vm.Add(P(vm, 309));
            vm.Add(P(vm, 100));

            Assert.Equal(309, vm.CaptainId);
            Assert.Equal(90m, vm.MoneyLeft);
        }

        [Fact]
        public async Task A_second_goalkeeper_is_refused()
        {
            var (vm, _) = await Build();
            vm.Add(P(vm, 100));

            Assert.Equal("No room for more goalkeepers", vm.WhyNot(P(vm, 200)));
        }

        [Fact]
        public async Task A_fifth_player_from_one_club_is_refused()
        {
            var (vm, _) = await Build();
            foreach (var id in new[] { 100, 101, 102, 105 }) vm.Add(P(vm, id));

            Assert.Equal("Already 4 from Club 1", vm.WhyNot(P(vm, 106)));
        }

        [Fact]
        public async Task Places_needed_for_other_positions_are_kept_free()
        {
            var (vm, _) = await Build();
            // Five defenders and four midfielders, no keeper and no forward:
            // the two places left are needed for those.
            foreach (var id in new[] { 101, 102, 201, 202, 301, 105, 106, 205, 206 }) vm.Add(P(vm, id));

            Assert.Equal("You need those places for other positions", vm.WhyNot(P(vm, 305)));
            Assert.Null(vm.WhyNot(P(vm, 300)));
            Assert.Null(vm.WhyNot(P(vm, 309)));
        }

        [Fact]
        public async Task A_full_legal_team_with_a_name_can_be_saved()
        {
            var (vm, api) = await Build();
            vm.TeamName = "Tower Ballers";
            foreach (var id in Squad) vm.Add(P(vm, id));
            vm.MakeCaptain(105);
            api.On(HttpMethod.Post, "api/fantasy/my-team", () => FakeApi.Json(SavedTeam(unlimited: true)));

            Assert.Null(vm.Problem);
            Assert.Equal("4-4-2", vm.Formation);
            await vm.SaveAsync();

            var body = Assert.Single(api.BodiesSentTo(HttpMethod.Post, "api/fantasy/my-team"));
            Assert.Contains("\"captainId\":105", body);
            Assert.False(vm.IsNew);
        }

        [Fact]
        public async Task Transfers_past_the_free_one_show_their_cost()
        {
            var (vm, _) = await Build(SavedTeam());

            vm.Remove(209);
            vm.Add(P(vm, 210));
            Assert.Equal(0, vm.TransferCost);

            vm.Remove(309);
            vm.Add(P(vm, 310));
            Assert.Equal(2, vm.TransfersThisWeek);
            Assert.Equal(4, vm.TransferCost);
        }

        [Fact]
        public async Task A_wildcard_makes_transfers_free()
        {
            var (vm, _) = await Build(SavedTeam());
            vm.Remove(209); vm.Add(P(vm, 210));
            vm.Remove(309); vm.Add(P(vm, 310));

            vm.ToggleChip("wildcard");

            Assert.Equal(0, vm.TransferCost);
        }

        [Fact]
        public async Task Selling_frees_money_from_the_bank()
        {
            var (vm, _) = await Build(SavedTeam());

            vm.Remove(202);           // £4.5m defender
            vm.Add(P(vm, 310));       // £5.5m forward

            Assert.Equal(45.5m, vm.MoneyLeft);
            Assert.Equal("3-4-3", vm.Formation);
        }

        [Fact]
        public async Task Removing_the_captain_hands_the_armband_on()
        {
            var (vm, _) = await Build(SavedTeam());

            vm.Remove(105);

            Assert.NotNull(vm.CaptainId);
            Assert.NotEqual(105, vm.CaptainId);
        }

        [Fact]
        public async Task Undo_puts_the_saved_team_back()
        {
            var (vm, _) = await Build(SavedTeam());
            vm.Remove(209); vm.Add(P(vm, 210));

            vm.ResetSelection();

            Assert.False(vm.HasChanges);
            Assert.Contains(209, vm.Selected);
        }

        [Fact]
        public async Task A_refused_save_shows_the_reason()
        {
            var (vm, api) = await Build(SavedTeam());
            vm.MakeCaptain(100);
            api.On(HttpMethod.Put, "api/fantasy/my-team", HttpStatusCode.BadRequest, "That's £1.0m over budget.");

            await vm.SaveAsync();

            Assert.False(vm.ToastSuccess);
            Assert.Equal("That's £1.0m over budget.", vm.ToastMessage);
        }

        [Fact]
        public async Task Ghost_shirts_fill_towards_a_four_four_two()
        {
            var (vm, _) = await Build();
            vm.Add(P(vm, 309));

            var slots = vm.EmptySlots;

            Assert.Equal(10, slots.Values.Sum());
            Assert.Equal((1, 4, 4, 1), (slots["GK"], slots["DEF"], slots["MID"], slots["FWD"]));
        }
    }
}
