using Ballers.Models;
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

        public async Task<PenaltyShootoutDto?> GetShootout(int fixtureId)
        {
            var response = await _httpClient.SendAsync(
                new HttpRequestMessage(HttpMethod.Get, $"api/penalty/{fixtureId}"));

            if (!response.IsSuccessStatusCode) return null;

            return await response.Content.ReadFromJsonAsync<PenaltyShootoutDto>();
        }

        // teamId is only honoured for admins, who use it to pick the home or
        // away side; a manager's team always comes from their account.
        public async Task SubmitKicks(int fixtureId, List<PenaltyKickInput> kicks, int? teamId = null)
        {
            var url = $"api/penalty/{fixtureId}/kicks" + (teamId is int id ? $"?teamId={id}" : "");
            var request = new HttpRequestMessage(HttpMethod.Post, url);
            request.Content = JsonContent.Create(new { kicks });
            var response = await _httpClient.SendAsync(request);
            if (!response.IsSuccessStatusCode)
                throw new Exception("Failed to submit penalty kicks.");
        }

        public async Task<List<PenaltyTableRowDto>> GetTable(int seasonId)
        {
            return await _httpClient.GetFromJsonAsync<List<PenaltyTableRowDto>>(
                $"api/penalty/table/{seasonId}") ?? new();
        }
    }
}
