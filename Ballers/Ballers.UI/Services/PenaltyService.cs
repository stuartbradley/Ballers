using Ballers.Models;
using Ballers.UI.Infrastructure;
using System.Net.Http.Json;

namespace Ballers.Services
{
    public class PenaltyService
    {
        private readonly HttpClient _httpClient;

        public PenaltyService(HttpClient httpClient)
        {
            _httpClient = httpClient;
        }

        public Task<PenaltyShootoutDto?> GetShootout(int fixtureId) =>
            _httpClient.GetOrDefault<PenaltyShootoutDto>($"api/penalty/{fixtureId}");

        // teamId is only honoured for admins, who use it to pick the home or
        // away side; a manager's team always comes from their account.
        public Task SubmitKicks(int fixtureId, List<PenaltyKickEntry> kicks, int? teamId = null) =>
            _httpClient.PostOk($"api/penalty/{fixtureId}/kicks" + (teamId is int id ? $"?teamId={id}" : ""),
                new SubmitPenaltyKicksRequest { Kicks = kicks }, "Failed to submit penalty kicks.");

        public Task<List<PenaltyTableRowDto>> GetTable(int seasonId) =>
            _httpClient.GetListOrEmpty<PenaltyTableRowDto>($"api/penalty/table/{seasonId}");
    }
}
