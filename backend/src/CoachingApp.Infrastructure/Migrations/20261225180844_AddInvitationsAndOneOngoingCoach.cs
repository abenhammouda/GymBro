using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoachingApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddInvitationsAndOneOngoingCoach : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CoachClients_AdherentId",
                table: "CoachClients");

            migrationBuilder.AddColumn<bool>(
                name: "EndedByAdherent",
                table: "CoachClients",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "HistorySharedUntil",
                table: "CoachClients",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ShareMeasures",
                table: "CoachClients",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "SharePhotos",
                table: "CoachClients",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "ShareSessions",
                table: "CoachClients",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "Invitations",
                columns: table => new
                {
                    InvitationId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CoachId = table.Column<int>(type: "int", nullable: false),
                    TokenHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    FirstName = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Email = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    Message = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    StartDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    PlannedEndDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CanceledAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeclinedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AcceptedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Invitations", x => x.InvitationId);
                    table.ForeignKey(
                        name: "FK_Invitations_Coaches_CoachId",
                        column: x => x.CoachId,
                        principalTable: "Coaches",
                        principalColumn: "CoachId",
                        onDelete: ReferentialAction.Cascade);
                });

            // L'index ci-dessous refuse deux suivis en cours : on garde le plus récent, les autres passent en « Inactive ».
            migrationBuilder.Sql(@"
WITH ongoing AS (
    SELECT Status, EndDate, InactiveReason,
           ROW_NUMBER() OVER (PARTITION BY AdherentId ORDER BY StartDate DESC, CoachClientId DESC) AS rn
    FROM CoachClients WHERE Status IN (0, 1))
UPDATE ongoing SET Status = 2, EndDate = GETUTCDATE(), InactiveReason = N'Un seul coach à la fois (B-011)' WHERE rn > 1;");

            migrationBuilder.CreateIndex(
                name: "UX_CoachClients_OneOngoingCoach",
                table: "CoachClients",
                column: "AdherentId",
                unique: true,
                filter: "[Status] IN (0, 1)");

            migrationBuilder.CreateIndex(
                name: "IX_Invitations_CoachId_CreatedAt",
                table: "Invitations",
                columns: new[] { "CoachId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Invitations_TokenHash",
                table: "Invitations",
                column: "TokenHash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Invitations");

            migrationBuilder.DropIndex(
                name: "UX_CoachClients_OneOngoingCoach",
                table: "CoachClients");

            migrationBuilder.DropColumn(
                name: "EndedByAdherent",
                table: "CoachClients");

            migrationBuilder.DropColumn(
                name: "HistorySharedUntil",
                table: "CoachClients");

            migrationBuilder.DropColumn(
                name: "ShareMeasures",
                table: "CoachClients");

            migrationBuilder.DropColumn(
                name: "SharePhotos",
                table: "CoachClients");

            migrationBuilder.DropColumn(
                name: "ShareSessions",
                table: "CoachClients");

            migrationBuilder.CreateIndex(
                name: "IX_CoachClients_AdherentId",
                table: "CoachClients",
                column: "AdherentId");
        }
    }
}
