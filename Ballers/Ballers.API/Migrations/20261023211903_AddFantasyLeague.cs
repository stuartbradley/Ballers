using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ballers.API.Migrations
{
    /// <inheritdoc />
    public partial class AddFantasyLeague : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FantasySettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Budget = table.Column<decimal>(type: "decimal(6,1)", precision: 6, scale: 1, nullable: false),
                    MaxPerClub = table.Column<int>(type: "int", nullable: false),
                    TransferPenalty = table.Column<int>(type: "int", nullable: false),
                    MaxBankedTransfers = table.Column<int>(type: "int", nullable: false),
                    DeadlineMinutesBefore = table.Column<int>(type: "int", nullable: false),
                    Appearance = table.Column<int>(type: "int", nullable: false),
                    GoalGk = table.Column<int>(type: "int", nullable: false),
                    GoalDef = table.Column<int>(type: "int", nullable: false),
                    GoalMid = table.Column<int>(type: "int", nullable: false),
                    GoalFwd = table.Column<int>(type: "int", nullable: false),
                    Assist = table.Column<int>(type: "int", nullable: false),
                    CleanSheetGk = table.Column<int>(type: "int", nullable: false),
                    CleanSheetDef = table.Column<int>(type: "int", nullable: false),
                    CleanSheetMid = table.Column<int>(type: "int", nullable: false),
                    ConcededPerPointLost = table.Column<int>(type: "int", nullable: false),
                    Motm = table.Column<int>(type: "int", nullable: false),
                    OwnGoal = table.Column<int>(type: "int", nullable: false),
                    YellowCard = table.Column<int>(type: "int", nullable: false),
                    RedCard = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FantasySettings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FantasyTeams",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    SeasonId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Bank = table.Column<decimal>(type: "decimal(6,1)", precision: 6, scale: 1, nullable: false),
                    FirstGameweek = table.Column<int>(type: "int", nullable: false),
                    LastLockedGameweek = table.Column<int>(type: "int", nullable: false),
                    FreeTransfers = table.Column<int>(type: "int", nullable: false),
                    PendingGameweek = table.Column<int>(type: "int", nullable: true),
                    PendingTransfers = table.Column<int>(type: "int", nullable: false),
                    PendingChip = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    WildcardFirstHalfUsed = table.Column<bool>(type: "bit", nullable: false),
                    WildcardSecondHalfUsed = table.Column<bool>(type: "bit", nullable: false),
                    TripleCaptainUsed = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FantasyTeams", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FantasyTeams_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_FantasyTeams_Seasons_SeasonId",
                        column: x => x.SeasonId,
                        principalTable: "Seasons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FantasyGameweekEntries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FantasyTeamId = table.Column<int>(type: "int", nullable: false),
                    Gameweek = table.Column<int>(type: "int", nullable: false),
                    CaptainPlayerId = table.Column<int>(type: "int", nullable: true),
                    Chip = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    TransfersMade = table.Column<int>(type: "int", nullable: false),
                    TransferCost = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FantasyGameweekEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FantasyGameweekEntries_FantasyTeams_FantasyTeamId",
                        column: x => x.FantasyTeamId,
                        principalTable: "FantasyTeams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FantasyPicks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FantasyTeamId = table.Column<int>(type: "int", nullable: false),
                    PlayerId = table.Column<int>(type: "int", nullable: false),
                    IsCaptain = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FantasyPicks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FantasyPicks_FantasyTeams_FantasyTeamId",
                        column: x => x.FantasyTeamId,
                        principalTable: "FantasyTeams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_FantasyPicks_Players_PlayerId",
                        column: x => x.PlayerId,
                        principalTable: "Players",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FantasyEntryPicks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EntryId = table.Column<int>(type: "int", nullable: false),
                    PlayerId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FantasyEntryPicks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FantasyEntryPicks_FantasyGameweekEntries_EntryId",
                        column: x => x.EntryId,
                        principalTable: "FantasyGameweekEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FantasyEntryPicks_EntryId",
                table: "FantasyEntryPicks",
                column: "EntryId");

            migrationBuilder.CreateIndex(
                name: "IX_FantasyGameweekEntries_FantasyTeamId_Gameweek",
                table: "FantasyGameweekEntries",
                columns: new[] { "FantasyTeamId", "Gameweek" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FantasyPicks_FantasyTeamId",
                table: "FantasyPicks",
                column: "FantasyTeamId");

            migrationBuilder.CreateIndex(
                name: "IX_FantasyPicks_PlayerId",
                table: "FantasyPicks",
                column: "PlayerId");

            migrationBuilder.CreateIndex(
                name: "IX_FantasyTeams_SeasonId",
                table: "FantasyTeams",
                column: "SeasonId");

            migrationBuilder.CreateIndex(
                name: "IX_FantasyTeams_UserId_SeasonId",
                table: "FantasyTeams",
                columns: new[] { "UserId", "SeasonId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FantasyEntryPicks");

            migrationBuilder.DropTable(
                name: "FantasyPicks");

            migrationBuilder.DropTable(
                name: "FantasySettings");

            migrationBuilder.DropTable(
                name: "FantasyGameweekEntries");

            migrationBuilder.DropTable(
                name: "FantasyTeams");
        }
    }
}
