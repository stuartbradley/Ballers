namespace Ballers.Shared
{
    /// <summary>The game's numbers and the season's gameweeks, for the rules page and the deadline.</summary>
    public class FantasyRulesDto
    {
        public decimal Budget { get; set; }
        public int SquadSize { get; set; }
        public int MaxPerClub { get; set; }
        public int TransferPenalty { get; set; }
        public int MaxBankedTransfers { get; set; }
        public FantasyScoringDto Scoring { get; set; } = new();
        public List<FantasyGameweekDto> Gameweeks { get; set; } = new();
        // The gameweek that locked most recently, and the one that locks next.
        public int? CurrentGameweek { get; set; }
        public int? NextGameweek { get; set; }
        public DateTime? NextDeadline { get; set; }
    }

    public class FantasyScoringDto
    {
        public int Appearance { get; set; }
        public int GoalGk { get; set; }
        public int GoalDef { get; set; }
        public int GoalMid { get; set; }
        public int GoalFwd { get; set; }
        public int Assist { get; set; }
        public int CleanSheetGk { get; set; }
        public int CleanSheetDef { get; set; }
        public int CleanSheetMid { get; set; }
        public int ConcededPerPointLost { get; set; }
        public int Motm { get; set; }
        public int OwnGoal { get; set; }
        public int YellowCard { get; set; }
        public int RedCard { get; set; }
    }

    public class FantasyGameweekDto
    {
        public int Number { get; set; }
        public DateTime Deadline { get; set; }
        public bool IsLocked { get; set; }
    }

    /// <summary>A player you can pick, with what they cost now.</summary>
    public class FantasyPlayerDto
    {
        public int PlayerId { get; set; }
        public string Name { get; set; } = "";
        public int Number { get; set; }
        public string Position { get; set; } = "";
        public int TeamId { get; set; }
        public string TeamName { get; set; } = "";
        public decimal Price { get; set; }
        public int TotalPoints { get; set; }
        // Average fantasy points over their last few games.
        public decimal Form { get; set; }
        public string? ImageUrl { get; set; }
    }

    /// <summary>The signed-in account's team: the squad for the next deadline and how the season is going.</summary>
    public class MyFantasyTeamDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public decimal Bank { get; set; }
        public decimal TeamValue { get; set; }
        public int FreeTransfers { get; set; }
        public int PendingTransfers { get; set; }
        // Points the pending transfers will cost when the deadline passes.
        public int PendingTransferCost { get; set; }
        // True until the team's first deadline: the squad can be rebuilt freely.
        public bool UnlimitedTransfers { get; set; }
        public string? PendingChip { get; set; }
        public bool WildcardAvailable { get; set; }
        public bool TripleCaptainAvailable { get; set; }
        public int? NextGameweek { get; set; }
        public DateTime? NextDeadline { get; set; }
        public int TotalPoints { get; set; }
        public int? Rank { get; set; }
        public int RankOf { get; set; }
        public string Formation { get; set; } = "";
        public List<FantasyPickDto> Picks { get; set; } = new();
        public List<FantasyGameweekScoreDto> History { get; set; } = new();
    }

    public class FantasyPickDto
    {
        public int PlayerId { get; set; }
        public string Name { get; set; } = "";
        public int Number { get; set; }
        public string Position { get; set; } = "";
        public int TeamId { get; set; }
        public string TeamName { get; set; } = "";
        public decimal Price { get; set; }
        public bool IsCaptain { get; set; }
        // Points in the gameweek being shown, captaincy included. Null when
        // the gameweek has no stats in for them yet.
        public int? Points { get; set; }
        public string? ImageUrl { get; set; }
    }

    public class FantasyGameweekScoreDto
    {
        public int Gameweek { get; set; }
        public int Points { get; set; }
        public int TransferCost { get; set; }
        public string? Chip { get; set; }
    }

    public class CreateFantasyTeamRequest
    {
        public string Name { get; set; } = "";
        public List<int> PlayerIds { get; set; } = new();
        public int CaptainId { get; set; }
    }

    public class SaveFantasyTeamRequest
    {
        public List<int> PlayerIds { get; set; } = new();
        public int CaptainId { get; set; }
        // "wildcard", "triple-captain", or null for none.
        public string? Chip { get; set; }
    }

    public class FantasyTableRowDto
    {
        public int Rank { get; set; }
        public int TeamId { get; set; }
        public string TeamName { get; set; } = "";
        public string ManagerName { get; set; } = "";
        public int TotalPoints { get; set; }
        public int LastGameweekPoints { get; set; }
        public bool IsMine { get; set; }
    }

    public class FantasyTableDto
    {
        public int? Gameweek { get; set; }
        public List<FantasyTableRowDto> Rows { get; set; } = new();
        // Best score in the last locked gameweek; more than one on a tie.
        public List<FantasyTableRowDto> GameweekWinners { get; set; } = new();
    }

    /// <summary>Any team as it was locked for one gameweek. Only ever a gameweek past its deadline.</summary>
    public class FantasyTeamViewDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string ManagerName { get; set; } = "";
        public int Gameweek { get; set; }
        public int Points { get; set; }
        public int TransferCost { get; set; }
        public string? Chip { get; set; }
        public int TotalPoints { get; set; }
        public string Formation { get; set; } = "";
        public List<FantasyPickDto> Picks { get; set; } = new();
        public List<int> LockedGameweeks { get; set; } = new();
    }

    public class FantasySettingsDto
    {
        public decimal Budget { get; set; }
        public int MaxPerClub { get; set; }
        public int TransferPenalty { get; set; }
        public int MaxBankedTransfers { get; set; }
        public int DeadlineMinutesBefore { get; set; }
        public FantasyScoringDto Scoring { get; set; } = new();
    }
}
