using Ballers.Services;
using Ballers.Shared;

namespace Ballers.ViewModels
{
    /// <summary>The fantasy league's overall table, and the last gameweek's top score.</summary>
    public class FantasyTableViewModel : ViewModelBase
    {
        private readonly FantasyService _fantasy;

        public FantasyTableViewModel(FantasyService fantasy) => _fantasy = fantasy;

        public bool Loading { get; private set; } = true;
        public FantasyTableDto Table { get; private set; } = new();

        public async Task InitializeAsync()
        {
            Table = await _fantasy.GetTable() ?? new();
            Loading = false;
            NotifyChanged();
        }
    }

    /// <summary>One fantasy team as it was locked for a gameweek, with its points.</summary>
    public class FantasyTeamViewModel : ViewModelBase
    {
        private readonly FantasyService _fantasy;

        public FantasyTeamViewModel(FantasyService fantasy) => _fantasy = fantasy;

        public bool Loading { get; private set; } = true;
        public FantasyTeamViewDto? Team { get; private set; }

        public int? Previous => Team == null ? null
            : Team.LockedGameweeks.Where(g => g < Team.Gameweek).Select(g => (int?)g).LastOrDefault();

        public int? Next => Team == null ? null
            : Team.LockedGameweeks.Where(g => g > Team.Gameweek).Select(g => (int?)g).FirstOrDefault();

        public async Task LoadAsync(int id, int? gameweek)
        {
            Loading = true;
            NotifyChanged();
            Team = await _fantasy.GetTeam(id, gameweek);
            Loading = false;
            NotifyChanged();
        }
    }
}
