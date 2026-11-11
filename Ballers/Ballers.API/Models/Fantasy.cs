namespace Ballers.API.Models
{
    /// <summary>
    /// One account's fantasy team for one season. The picks are the squad as it
    /// stands now, for the next deadline; what was locked in for each gameweek
    /// is kept separately in <see cref="FantasyGameweekEntry"/>, so changing the
    /// squad never rewrites a gameweek that has already been scored.
    /// </summary>
    public class FantasyTeam
    {
        public int Id { get; set; }
        public string UserId { get; set; } = "";
        public ApplicationUser? User { get; set; }
        public int SeasonId { get; set; }
        public Season? Season { get; set; }
        public string Name { get; set; } = "";

        // Money left over after buying the squad, at the prices paid and sold at.
        public decimal Bank { get; set; }

        // Points count from this gameweek on: the first deadline after joining.
        public int FirstGameweek { get; set; }

        // The last gameweek whose squad has been locked into an entry. Picks are
        // only ever changed after locking every deadline that has passed, so the
        // picks are always what was in place at the next deadline to lock.
        public int LastLockedGameweek { get; set; }

        // Free transfers available for the next deadline.
        public int FreeTransfers { get; set; } = 1;

        // Transfers and chip for the gameweek that locks next. Cleared when it
        // locks; a gameweek number that has already locked means stale, ignore.
        public int? PendingGameweek { get; set; }
        public int PendingTransfers { get; set; }
        public string? PendingChip { get; set; }

        // A wildcard in each half of the season, a triple captain once.
        public bool WildcardFirstHalfUsed { get; set; }
        public bool WildcardSecondHalfUsed { get; set; }
        public bool TripleCaptainUsed { get; set; }

        public DateTime CreatedAt { get; set; }

        public ICollection<FantasyPick> Picks { get; set; } = new List<FantasyPick>();
        public ICollection<FantasyGameweekEntry> Entries { get; set; } = new List<FantasyGameweekEntry>();
    }

    /// <summary>A player in a fantasy team's current squad.</summary>
    public class FantasyPick
    {
        public int Id { get; set; }
        public int FantasyTeamId { get; set; }
        public FantasyTeam? FantasyTeam { get; set; }
        public int PlayerId { get; set; }
        public Player? Player { get; set; }
        public bool IsCaptain { get; set; }
    }

    /// <summary>
    /// The squad a fantasy team had when a gameweek's deadline passed, and what
    /// it cost to get there. Points are worked out from the match stats each
    /// time, so a corrected stat sheet corrects every fantasy score with it.
    /// </summary>
    public class FantasyGameweekEntry
    {
        public int Id { get; set; }
        public int FantasyTeamId { get; set; }
        public FantasyTeam? FantasyTeam { get; set; }
        public int Gameweek { get; set; }
        public int? CaptainPlayerId { get; set; }
        public string? Chip { get; set; }
        public int TransfersMade { get; set; }
        // Points taken off for transfers beyond the free ones.
        public int TransferCost { get; set; }
        public ICollection<FantasyEntryPick> Picks { get; set; } = new List<FantasyEntryPick>();
    }

    public class FantasyEntryPick
    {
        public int Id { get; set; }
        public int EntryId { get; set; }
        public FantasyGameweekEntry? Entry { get; set; }
        public int PlayerId { get; set; }
    }

    /// <summary>
    /// The fantasy game's numbers, one row, editable by an admin. Penalties are
    /// stored as negative numbers so every value is simply added.
    /// </summary>
    public class FantasySettings
    {
        public int Id { get; set; }

        public decimal Budget { get; set; } = 100.0m;
        public int MaxPerClub { get; set; } = 4;
        public int TransferPenalty { get; set; } = 4;
        public int MaxBankedTransfers { get; set; } = 2;
        public int DeadlineMinutesBefore { get; set; } = 60;

        public int Appearance { get; set; } = 2;
        public int GoalGk { get; set; } = 6;
        public int GoalDef { get; set; } = 6;
        public int GoalMid { get; set; } = 5;
        public int GoalFwd { get; set; } = 4;
        public int Assist { get; set; } = 3;
        public int CleanSheetGk { get; set; } = 4;
        public int CleanSheetDef { get; set; } = 4;
        public int CleanSheetMid { get; set; } = 1;
        // GK and DEF lose a point for every this-many goals conceded.
        public int ConcededPerPointLost { get; set; } = 2;
        public int Motm { get; set; } = 3;
        public int OwnGoal { get; set; } = -2;
        public int YellowCard { get; set; } = -1;
        public int RedCard { get; set; } = -3;
    }
}
