using Ballers.Shared;
using Microsoft.EntityFrameworkCore;

namespace Ballers.API.Services
{
    // Games the admin awards 3-0 because one side couldn't field a team.
    public partial class FixtureService
    {
        /// <summary>
        /// League fixtures in the active season that can still be awarded as a
        /// walkover (no stats in from either side), plus those that already are.
        /// </summary>
        public async Task<List<WalkoverFixtureDto>> GetWalkoverFixturesAsync()
        {
            return await _db.Fixtures.AsNoTracking()
                .Where(f => f.Season!.IsActive && !f.IsKnockout
                         && (f.IsWalkover || (!f.HomeStatsSubmitted && !f.AwayStatsSubmitted && !f.IsPlayed)))
                .OrderBy(f => f.MatchNumber)
                .ThenBy(f => f.Kickoff)
                .Select(f => new WalkoverFixtureDto
                {
                    Id = f.Id,
                    Week = f.MatchNumber,
                    Kickoff = f.Kickoff,
                    WindowStart = f.WindowStart,
                    HomeTeamId = f.HomeTeamId,
                    HomeTeam = f.HomeTeam!.Name,
                    AwayTeamId = f.AwayTeamId,
                    AwayTeam = f.AwayTeam!.Name,
                    IsWalkover = f.IsWalkover,
                    HomeScore = f.HomeScore,
                    AwayScore = f.AwayScore
                })
                .ToListAsync();
        }

        // See Fixture.AwardWalkover for the rules. Returns why it can't be
        // awarded, or null once it has been.
        public async Task<string?> AwardWalkoverAsync(int fixtureId, int winnerTeamId)
        {
            var f = await _db.Fixtures.FindAsync(fixtureId)
                ?? throw new KeyNotFoundException("Fixture not found.");

            var hasStats = await _db.FixturePlayerStats.AnyAsync(s => s.FixtureId == fixtureId);
            var problem = f.AwardWalkover(winnerTeamId, hasStats);
            if (problem != null) return problem;

            await _db.SaveChangesAsync();
            return null;
        }

        public async Task<string?> UndoWalkoverAsync(int fixtureId)
        {
            var f = await _db.Fixtures.FindAsync(fixtureId)
                ?? throw new KeyNotFoundException("Fixture not found.");

            var problem = f.UndoWalkover();
            if (problem != null) return problem;

            await _db.SaveChangesAsync();
            return null;
        }
    }
}
