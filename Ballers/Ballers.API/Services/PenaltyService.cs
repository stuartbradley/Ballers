using Ballers.API.Data;
using Ballers.API.Models;
using Ballers.Models;
using Microsoft.EntityFrameworkCore;

namespace Ballers.API.Services
{
    public interface IPenaltyService
    {
        Task<List<PenaltyTableRowDto>> GetTableAsync(int seasonId);
        Task<(List<PenaltyKickResultDto> HomeKicks, List<PenaltyKickResultDto> AwayKicks)?> GetShootoutAsync(int fixtureId);
        Task SubmitKicksAsync(int fixtureId, int teamId, List<PenaltyKickEntry> kicks);
    }

    public class PenaltyService : IPenaltyService
    {
        private readonly ApplicationDbContext _db;

        public PenaltyService(ApplicationDbContext db) => _db = db;

        public async Task<List<PenaltyTableRowDto>> GetTableAsync(int seasonId)
        {
            var teams = await _db.Teams
                .Where(t => _db.Fixtures.Any(f =>
                    f.SeasonId == seasonId &&
                    (f.HomeTeamId == t.Id || f.AwayTeamId == t.Id)))
                .ToListAsync();

            // A walkover's kicks don't count: it goes in the table below as a
            // shootout won 3-0 by the side that was awarded the game.
            var shootouts = await _db.PenaltyShootouts
                .Include(s => s.Fixture)
                .Include(s => s.Kicks)
                .Where(s => s.Fixture!.SeasonId == seasonId && !s.Fixture.IsWalkover)
                .ToListAsync();

            var results = new List<(int HomeId, int AwayId, int Home, int Away)>();
            foreach (var shootout in shootouts)
            {
                var fixture = shootout.Fixture!;
                var homeKicks = shootout.Kicks.Where(k => k.TeamId == fixture.HomeTeamId).ToList();
                var awayKicks = shootout.Kicks.Where(k => k.TeamId == fixture.AwayTeamId).ToList();
                if (homeKicks.Count == 0 || awayKicks.Count == 0) continue;

                results.Add((fixture.HomeTeamId, fixture.AwayTeamId,
                    homeKicks.Count(k => k.Scored), awayKicks.Count(k => k.Scored)));
            }

            var walkovers = await _db.Fixtures
                .Where(f => f.SeasonId == seasonId && f.IsWalkover)
                .Select(f => new { f.HomeTeamId, f.AwayTeamId, f.HomeScore, f.AwayScore })
                .ToListAsync();
            foreach (var w in walkovers)
            {
                bool homeWon = w.HomeScore > w.AwayScore;
                results.Add((w.HomeTeamId, w.AwayTeamId,
                    homeWon ? Fixture.WalkoverGoals : 0,
                    homeWon ? 0 : Fixture.WalkoverGoals));
            }

            var table = new List<PenaltyTableRowDto>();

            foreach (var team in teams)
            {
                var row = new PenaltyTableRowDto { Team = team.Name };

                foreach (var (homeId, awayId, homeScore, awayScore) in results)
                {
                    bool isHome = homeId == team.Id;
                    bool isAway = awayId == team.Id;
                    if (!isHome && !isAway) continue;

                    row.Played++;

                    if (isHome)
                    {
                        row.PenaltiesFor += homeScore;
                        row.PenaltiesAgainst += awayScore;
                        if (homeScore > awayScore) row.Won++;
                        else if (homeScore == awayScore) row.Drawn++;
                        else row.Lost++;
                    }
                    else
                    {
                        row.PenaltiesFor += awayScore;
                        row.PenaltiesAgainst += homeScore;
                        if (awayScore > homeScore) row.Won++;
                        else if (awayScore == homeScore) row.Drawn++;
                        else row.Lost++;
                    }
                }

                table.Add(row);
            }

            var ordered = table
                .OrderByDescending(t => t.Points)
                .ThenByDescending(t => t.PenaltyDifference)
                .ThenByDescending(t => t.PenaltiesFor)
                .ToList();

            for (int i = 0; i < ordered.Count; i++)
                ordered[i].Position = i + 1;

            return ordered;
        }

        public async Task<(List<PenaltyKickResultDto> HomeKicks, List<PenaltyKickResultDto> AwayKicks)?> GetShootoutAsync(int fixtureId)
        {
            var fixture = await _db.Fixtures.FindAsync(fixtureId);
            if (fixture == null) return null;

            var shootout = await _db.PenaltyShootouts
                .Include(s => s.Kicks)
                    .ThenInclude(k => k.Player)
                .FirstOrDefaultAsync(s => s.FixtureId == fixtureId);

            if (shootout == null)
                return (new List<PenaltyKickResultDto>(), new List<PenaltyKickResultDto>());

            var homeKicks = shootout.Kicks
                .Where(k => k.TeamId == fixture.HomeTeamId)
                .OrderBy(k => k.Order)
                .Select(k => new PenaltyKickResultDto { Order = k.Order, PlayerId = k.PlayerId, PlayerName = k.Player!.Name, Scored = k.Scored })
                .ToList();

            var awayKicks = shootout.Kicks
                .Where(k => k.TeamId == fixture.AwayTeamId)
                .OrderBy(k => k.Order)
                .Select(k => new PenaltyKickResultDto { Order = k.Order, PlayerId = k.PlayerId, PlayerName = k.Player!.Name, Scored = k.Scored })
                .ToList();

            return (homeKicks, awayKicks);
        }

        public async Task SubmitKicksAsync(int fixtureId, int teamId, List<PenaltyKickEntry> kicks)
        {
            var fixture = await _db.Fixtures.FindAsync(fixtureId)
                ?? throw new KeyNotFoundException($"Fixture {fixtureId} not found.");

            if (!fixture.IsPlayed)
                throw new InvalidOperationException("Penalty kicks can only be submitted after the match is played.");

            if (kicks.Count != 5)
                throw new ArgumentException("Exactly 5 penalty kicks must be submitted.");

            var playerIds = kicks.Select(k => k.PlayerId).ToList();
            var players = await _db.Players
                .Where(p => playerIds.Contains(p.Id) && p.TeamId == teamId)
                .ToDictionaryAsync(p => p.Id);

            if (players.Count != kicks.Count)
                throw new ArgumentException("One or more players not found for this team.");

            var shootout = await _db.PenaltyShootouts.FirstOrDefaultAsync(s => s.FixtureId == fixtureId);
            if (shootout == null)
            {
                shootout = new PenaltyShootout { FixtureId = fixtureId };
                _db.PenaltyShootouts.Add(shootout);
                await _db.SaveChangesAsync();
            }

            var existing = await _db.PenaltyKicks
                .Where(k => k.ShootoutId == shootout.Id && k.TeamId == teamId)
                .ToListAsync();
            _db.PenaltyKicks.RemoveRange(existing);

            foreach (var kick in kicks)
            {
                _db.PenaltyKicks.Add(new PenaltyKick
                {
                    ShootoutId = shootout.Id,
                    PlayerId = kick.PlayerId,
                    TeamId = teamId,
                    Order = kick.Order,
                    Scored = kick.Scored
                });
            }

            await _db.SaveChangesAsync();
        }
    }
}
