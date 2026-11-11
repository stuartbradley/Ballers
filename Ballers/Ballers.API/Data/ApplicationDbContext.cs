using Ballers.API.Events;
using Ballers.API.Models;
using Ballers.Shared;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Ballers.API.Data
{
    public class ApplicationDbContext:IdentityDbContext<ApplicationUser>
    {
        private readonly IDomainEventDispatcher? _events;

        // The dispatcher is optional so tests can build a context without one;
        // events raised there are then simply dropped on save.
        public ApplicationDbContext(DbContextOptions dbContextOptions, IDomainEventDispatcher? events = null)
            : base(dbContextOptions)
        {
            _events = events;
        }

        /// <summary>
        /// Saves, then hands any events the saved entities raised to their
        /// handlers. They are taken before the save so a handler that saves in
        /// turn does not see them again.
        /// </summary>
        public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            var raised = ChangeTracker.Entries<IHasDomainEvents>()
                .SelectMany(e => e.Entity.TakeDomainEvents())
                .ToList();

            var saved = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);

            if (_events != null && raised.Count > 0)
                await _events.PublishAsync(raised, cancellationToken);

            return saved;
        }

        public DbSet<Team> Teams  => Set<Team>();
        public DbSet<Season> Seasons => Set<Season>();
        public DbSet<Fixture> Fixtures => Set<Fixture>();
        public DbSet<Player> Players => Set<Player>();
        public DbSet<FixturePlayerStat> FixturePlayerStats => Set<FixturePlayerStat>();
        public DbSet<FixturePlayer> FixturePlayers => Set<FixturePlayer>();
        public DbSet<PenaltyShootout> PenaltyShootouts => Set<PenaltyShootout>();
        public DbSet<PenaltyKick> PenaltyKicks => Set<PenaltyKick>();
        public DbSet<FairplayRating> FairplayRatings => Set<FairplayRating>();
        public DbSet<Referee> Referees => Set<Referee>();
        public DbSet<KnockoutFixture> KnockoutFixtures => Set<KnockoutFixture>();
        public DbSet<Notification> Notifications => Set<Notification>();
        public DbSet<NotificationSetting> NotificationSettings => Set<NotificationSetting>();
        public DbSet<LeagueSetting> LeagueSettings => Set<LeagueSetting>();
        public DbSet<MatchOfTheDayPost> MatchOfTheDayPosts => Set<MatchOfTheDayPost>();
        public DbSet<MatchOfTheDayPhoto> MatchOfTheDayPhotos => Set<MatchOfTheDayPhoto>();
        public DbSet<Photographer> Photographers => Set<Photographer>();
        public DbSet<Gallery> Galleries => Set<Gallery>();
        public DbSet<GalleryPhoto> GalleryPhotos => Set<GalleryPhoto>();
        public DbSet<PlayerCardStats> PlayerCards => Set<PlayerCardStats>();
        public DbSet<PlayerPointsAward> PlayerPointsAwards => Set<PlayerPointsAward>();
        public DbSet<PlayerAccountRequest> PlayerAccountRequests => Set<PlayerAccountRequest>();
        public DbSet<FantasyTeam> FantasyTeams => Set<FantasyTeam>();
        public DbSet<FantasyPick> FantasyPicks => Set<FantasyPick>();
        public DbSet<FantasyGameweekEntry> FantasyGameweekEntries => Set<FantasyGameweekEntry>();
        public DbSet<FantasyEntryPick> FantasyEntryPicks => Set<FantasyEntryPick>();
        public DbSet<FantasySettings> FantasySettings => Set<FantasySettings>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            builder.Entity<NotificationSetting>().HasKey(s => s.Type);

            builder.Entity<Notification>()
                .HasOne(n => n.User)
                .WithMany()
                .HasForeignKey(n => n.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            // HOME TEAM RELATIONSHIP
            builder.Entity<Fixture>()
                .HasOne(f => f.HomeTeam)
                .WithMany()
                .HasForeignKey(f => f.HomeTeamId)
                .OnDelete(DeleteBehavior.Restrict);

            // AWAY TEAM RELATIONSHIP
            builder.Entity<Fixture>()
                .HasOne(f => f.AwayTeam)
                .WithMany()
                .HasForeignKey(f => f.AwayTeamId)
                .OnDelete(DeleteBehavior.Restrict);

            // SEASON RELATIONSHIP
            builder.Entity<Fixture>()
                .HasOne(f => f.Season)
                .WithMany(s => s.Fixtures)
                .HasForeignKey(f => f.SeasonId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<Player>()
                .HasOne(p => p.Team)
                .WithMany()
                .HasForeignKey(p => p.TeamId)
                .OnDelete(DeleteBehavior.Cascade);
            
            builder.Entity<FixturePlayerStat>()
                .HasOne(s => s.Player)
                .WithMany()
                .HasForeignKey(s => s.PlayerId)
                .OnDelete(DeleteBehavior.Cascade);
            builder.Entity<FixturePlayerStat>()
                .HasOne(s => s.Fixture)
                .WithMany(f => f.FixturePlayerStats)
                .HasForeignKey(s => s.FixtureId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<PenaltyShootout>()
                .HasOne(s => s.Fixture)
                .WithOne()
                .HasForeignKey<PenaltyShootout>(s => s.FixtureId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<PenaltyKick>()
                .HasOne(k => k.Shootout)
                .WithMany(s => s.Kicks)
                .HasForeignKey(k => k.ShootoutId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<PenaltyKick>()
                .HasOne(k => k.Player)
                .WithMany()
                .HasForeignKey(k => k.PlayerId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<PenaltyKick>()
                .HasOne(k => k.Team)
                .WithMany()
                .HasForeignKey(k => k.TeamId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<FixturePlayer>()
                .HasIndex(fp => new { fp.FixtureId, fp.PlayerId })
                .IsUnique();

            builder.Entity<FairplayRating>()
                .HasOne(r => r.Fixture)
                .WithMany()
                .HasForeignKey(r => r.FixtureId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<FairplayRating>()
                .HasOne(r => r.Team)
                .WithMany()
                .HasForeignKey(r => r.TeamId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<FairplayRating>()
                .HasIndex(r => new { r.FixtureId, r.TeamId })
                .IsUnique();

            builder.Entity<Fixture>()
                .HasOne(f => f.Referee)
                .WithMany(r => r.Fixtures)
                .HasForeignKey(f => f.RefereeId)
                .OnDelete(DeleteBehavior.SetNull);

            builder.Entity<KnockoutFixture>()
                .HasOne(k => k.Season)
                .WithMany()
                .HasForeignKey(k => k.SeasonId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<KnockoutFixture>()
                .HasOne(k => k.HomeTeam)
                .WithMany()
                .HasForeignKey(k => k.HomeTeamId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<KnockoutFixture>()
                .HasOne(k => k.AwayTeam)
                .WithMany()
                .HasForeignKey(k => k.AwayTeamId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<KnockoutFixture>()
                .HasOne(k => k.LinkedFixture)
                .WithMany()
                .HasForeignKey(k => k.LinkedFixtureId)
                .OnDelete(DeleteBehavior.NoAction);

            builder.Entity<Fixture>()
                .HasOne(f => f.HomeCaptain).WithMany()
                .HasForeignKey(f => f.HomeCaptainId).OnDelete(DeleteBehavior.NoAction);
            builder.Entity<Fixture>()
                .HasOne(f => f.HomeViceCaptain).WithMany()
                .HasForeignKey(f => f.HomeViceCaptainId).OnDelete(DeleteBehavior.NoAction);
            builder.Entity<Fixture>()
                .HasOne(f => f.AwayCaptain).WithMany()
                .HasForeignKey(f => f.AwayCaptainId).OnDelete(DeleteBehavior.NoAction);
            builder.Entity<Fixture>()
                .HasOne(f => f.AwayViceCaptain).WithMany()
                .HasForeignKey(f => f.AwayViceCaptainId).OnDelete(DeleteBehavior.NoAction);

            // Matches the captaincy relationships above: NoAction keeps SQL Server
            // from rejecting the multiple cascade paths Fixture -> Player.
            builder.Entity<Fixture>()
                .HasOne(f => f.TrueMotmPlayer).WithMany()
                .HasForeignKey(f => f.TrueMotmPlayerId).OnDelete(DeleteBehavior.NoAction);

            builder.Entity<MatchOfTheDayPost>()
                .HasOne(p => p.Fixture)
                .WithMany()
                .HasForeignKey(p => p.FixtureId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<MatchOfTheDayPhoto>()
                .HasOne(ph => ph.Post)
                .WithMany(p => p.Photos)
                .HasForeignKey(ph => ph.PostId)
                .OnDelete(DeleteBehavior.Cascade);

            // One gallery per fixture, which is what makes "does this fixture have
            // a gallery?" a single cheap lookup from the fixture page.
            builder.Entity<Gallery>()
                .HasIndex(g => g.FixtureId)
                .IsUnique();

            builder.Entity<Gallery>()
                .HasOne(g => g.Fixture)
                .WithMany()
                .HasForeignKey(g => g.FixtureId)
                .OnDelete(DeleteBehavior.Cascade);

            // Deleting a photographer leaves their galleries in place, uncredited,
            // rather than taking the photos with them.
            builder.Entity<Gallery>()
                .HasOne(g => g.Photographer)
                .WithMany()
                .HasForeignKey(g => g.PhotographerId)
                .OnDelete(DeleteBehavior.SetNull);

            builder.Entity<GalleryPhoto>()
                .HasOne(p => p.Gallery)
                .WithMany(g => g.Photos)
                .HasForeignKey(p => p.GalleryId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<GalleryPhoto>()
                .HasIndex(p => new { p.GalleryId, p.SortOrder });

            // TeamId has always worked by convention; spelled out here so the new
            // PlayerId sitting beside it is configured in one obvious place.
            // ClientSetNull is the convention default it already had — stated
            // explicitly rather than changed, so no existing foreign key moves.
            builder.Entity<ApplicationUser>()
                .HasOne(u => u.Team)
                .WithMany()
                .HasForeignKey(u => u.TeamId)
                .OnDelete(DeleteBehavior.ClientSetNull);

            // Removing a player from a squad must not delete their login with them.
            builder.Entity<ApplicationUser>()
                .HasOne(u => u.Player)
                .WithMany()
                .HasForeignKey(u => u.PlayerId)
                .OnDelete(DeleteBehavior.SetNull);

            builder.Entity<PlayerCardStats>()
                .HasOne(s => s.Player)
                .WithOne()
                .HasForeignKey<PlayerCardStats>(s => s.PlayerId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<PlayerCardStats>()
                .HasIndex(s => s.PlayerId)
                .IsUnique();

            builder.Entity<PlayerPointsAward>()
                .HasOne(a => a.Player)
                .WithMany()
                .HasForeignKey(a => a.PlayerId)
                .OnDelete(DeleteBehavior.Cascade);

            // NoAction for the same reason as the captaincy and true-MOTM links:
            // cascading from both Player and Fixture is a multiple cascade path,
            // which SQL Server refuses.
            builder.Entity<PlayerPointsAward>()
                .HasOne(a => a.Fixture)
                .WithMany()
                .HasForeignKey(a => a.FixtureId)
                .OnDelete(DeleteBehavior.NoAction);

            // The guarantee that a fixture is never paid out twice, and so the
            // thing that lets the payout job be re-run freely.
            builder.Entity<PlayerPointsAward>()
                .HasIndex(a => new { a.PlayerId, a.FixtureId })
                .IsUnique();

            builder.Entity<PlayerAccountRequest>()
                .HasOne(r => r.User)
                .WithMany()
                .HasForeignKey(r => r.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<PlayerAccountRequest>()
                .HasOne(r => r.RequestedTeam)
                .WithMany()
                .HasForeignKey(r => r.RequestedTeamId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<PlayerAccountRequest>()
                .HasOne(r => r.RequestedPlayer)
                .WithMany()
                .HasForeignKey(r => r.RequestedPlayerId)
                .OnDelete(DeleteBehavior.SetNull);

            // Managers read their queue by team and status on every squad page load.
            builder.Entity<PlayerAccountRequest>()
                .HasIndex(r => new { r.RequestedTeamId, r.Status });

            // ── Fantasy ──
            // One team per account per season.
            builder.Entity<FantasyTeam>()
                .HasIndex(t => new { t.UserId, t.SeasonId })
                .IsUnique();

            builder.Entity<FantasyTeam>()
                .HasOne(t => t.User)
                .WithMany()
                .HasForeignKey(t => t.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<FantasyTeam>()
                .HasOne(t => t.Season)
                .WithMany()
                .HasForeignKey(t => t.SeasonId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<FantasyTeam>().Property(t => t.Name).HasMaxLength(30);
            builder.Entity<FantasyTeam>().Property(t => t.Bank).HasPrecision(6, 1);
            builder.Entity<FantasyTeam>().Property(t => t.PendingChip).HasMaxLength(20);

            builder.Entity<FantasyPick>()
                .HasOne(p => p.FantasyTeam)
                .WithMany(t => t.Picks)
                .HasForeignKey(p => p.FantasyTeamId)
                .OnDelete(DeleteBehavior.Cascade);

            // Restrict, not cascade: SQL Server refuses a second cascade path from
            // Players (the other runs Players -> AspNetUsers.PlayerId -> FantasyTeams).
            // Players are never deleted outside the debug wipe, which clears
            // fantasy teams first.
            builder.Entity<FantasyPick>()
                .HasOne(p => p.Player)
                .WithMany()
                .HasForeignKey(p => p.PlayerId)
                .OnDelete(DeleteBehavior.Restrict);

            // A deadline locks once per team, however many requests race to lock it.
            builder.Entity<FantasyGameweekEntry>()
                .HasIndex(e => new { e.FantasyTeamId, e.Gameweek })
                .IsUnique();

            builder.Entity<FantasyGameweekEntry>()
                .HasOne(e => e.FantasyTeam)
                .WithMany(t => t.Entries)
                .HasForeignKey(e => e.FantasyTeamId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<FantasyGameweekEntry>().Property(e => e.Chip).HasMaxLength(20);

            // No foreign key to the player: a locked gameweek is history and
            // stays as it was even if the player is later removed.
            builder.Entity<FantasyEntryPick>()
                .HasOne(p => p.Entry)
                .WithMany(e => e.Picks)
                .HasForeignKey(p => p.EntryId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<FantasySettings>().Property(s => s.Budget).HasPrecision(6, 1);
        }

    }
}
