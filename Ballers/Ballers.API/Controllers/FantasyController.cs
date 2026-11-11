using Ballers.API.Authorization;
using Ballers.API.Models;
using Ballers.API.Services;
using Ballers.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Ballers.API.Controllers
{
    /// <summary>
    /// The fantasy league. The rules, the player list, the table and locked
    /// teams are public; building and changing a team is for players and
    /// managers.
    /// </summary>
    [Route("api/fantasy")]
    [ApiController]
    public class FantasyController : ControllerBase
    {
        private readonly IFantasyService _fantasy;
        private readonly UserManager<ApplicationUser> _userManager;

        public FantasyController(IFantasyService fantasy, UserManager<ApplicationUser> userManager)
        {
            _fantasy = fantasy;
            _userManager = userManager;
        }

        /// <summary>204 when there is no season running.</summary>
        [HttpGet("rules")]
        public async Task<IActionResult> GetRules()
        {
            var rules = await _fantasy.GetRulesAsync(DateTime.UtcNow);
            return rules == null ? NoContent() : Ok(rules);
        }

        [HttpGet("players")]
        public async Task<ActionResult<List<FantasyPlayerDto>>> GetPlayers()
            => await _fantasy.GetPlayersAsync(DateTime.UtcNow);

        [HttpGet("table")]
        public async Task<ActionResult<FantasyTableDto>> GetTable()
            => await _fantasy.GetTableAsync(_userManager.GetUserId(User), DateTime.UtcNow);

        /// <summary>
        /// A team as locked for a gameweek, the latest by default. 404 until the
        /// team's first deadline has passed: nobody sees a squad before then.
        /// </summary>
        [HttpGet("teams/{id:int}")]
        public async Task<IActionResult> GetTeam(int id, [FromQuery] int? gameweek)
        {
            var view = await _fantasy.GetTeamViewAsync(id, gameweek, DateTime.UtcNow);
            return view == null ? NotFound() : Ok(view);
        }

        /// <summary>The signed-in account's team. 204 when they haven't made one yet.</summary>
        [HttpGet("my-team")]
        [Authorize(Policy = Policies.FantasyEntrant)]
        public async Task<IActionResult> GetMyTeam()
        {
            var team = await _fantasy.GetMyTeamAsync(_userManager.GetUserId(User)!, DateTime.UtcNow);
            return team == null ? NoContent() : Ok(team);
        }

        [HttpPost("my-team")]
        [Authorize(Policy = Policies.FantasyEntrant)]
        public async Task<IActionResult> CreateMyTeam(CreateFantasyTeamRequest request)
            => this.ToActionResult(await _fantasy.CreateTeamAsync(_userManager.GetUserId(User)!, request, DateTime.UtcNow));

        /// <summary>Transfers, captain and chip for the next deadline, in one go.</summary>
        [HttpPut("my-team")]
        [Authorize(Policy = Policies.FantasyEntrant)]
        public async Task<IActionResult> SaveMyTeam(SaveFantasyTeamRequest request)
            => this.ToActionResult(await _fantasy.SaveTeamAsync(_userManager.GetUserId(User)!, request, DateTime.UtcNow));

        [HttpGet("settings")]
        [Authorize(Policy = Policies.SiteAdmin)]
        public async Task<ActionResult<FantasySettingsDto>> GetSettings()
            => await _fantasy.GetSettingsAsync();

        [HttpPut("settings")]
        [Authorize(Policy = Policies.SiteAdmin)]
        public async Task<IActionResult> UpdateSettings(FantasySettingsDto settings)
            => this.ToActionResult(await _fantasy.UpdateSettingsAsync(settings));
    }
}
