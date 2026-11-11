using Ballers.Shared;
using Ballers.UI.Infrastructure;

namespace Ballers.Services
{
    public class FantasyService
    {
        private readonly HttpClient _http;

        public FantasyService(HttpClient http) => _http = http;

        /// <summary>Null when there is no season running, or the API could not be reached.</summary>
        public Task<FantasyRulesDto?> GetRules() =>
            _http.GetOrDefault<FantasyRulesDto>("api/fantasy/rules");

        public Task<List<FantasyPlayerDto>> GetPlayers() =>
            _http.GetListOrEmpty<FantasyPlayerDto>("api/fantasy/players");

        /// <summary>Null when the account hasn't made a team yet.</summary>
        public Task<MyFantasyTeamDto?> GetMyTeam() =>
            _http.GetOrDefault<MyFantasyTeamDto>("api/fantasy/my-team");

        public Task<MyFantasyTeamDto?> CreateTeam(CreateFantasyTeamRequest request) =>
            _http.PostOk<MyFantasyTeamDto>("api/fantasy/my-team", request, "Couldn't create your team.");

        public Task<MyFantasyTeamDto?> SaveTeam(SaveFantasyTeamRequest request) =>
            _http.PutOk<MyFantasyTeamDto>("api/fantasy/my-team", request, "Couldn't save your team.");

        public Task<FantasyTableDto?> GetTable() =>
            _http.GetOrDefault<FantasyTableDto>("api/fantasy/table");

        /// <summary>Null when the team doesn't exist or hasn't reached its first deadline.</summary>
        public Task<FantasyTeamViewDto?> GetTeam(int id, int? gameweek = null) =>
            _http.GetOrDefault<FantasyTeamViewDto>(gameweek is int g
                ? $"api/fantasy/teams/{id}?gameweek={g}"
                : $"api/fantasy/teams/{id}");

        public Task<FantasySettingsDto?> GetSettings() =>
            _http.GetOrDefault<FantasySettingsDto>("api/fantasy/settings");

        public Task SaveSettings(FantasySettingsDto settings) =>
            _http.PutOk("api/fantasy/settings", settings, "Couldn't save the fantasy settings.");
    }
}
