using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoachingApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAiQuota : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MonthlyAiAnalyses",
                table: "SubscriptionTiers",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "AiUsageLogs",
                columns: table => new
                {
                    AiUsageLogId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CoachId = table.Column<int>(type: "int", nullable: false),
                    Feature = table.Column<int>(type: "int", nullable: false),
                    Model = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Success = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AiUsageLogs", x => x.AiUsageLogId);
                    table.ForeignKey(
                        name: "FK_AiUsageLogs_Coaches_CoachId",
                        column: x => x.CoachId,
                        principalTable: "Coaches",
                        principalColumn: "CoachId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.UpdateData(
                table: "SubscriptionTiers",
                keyColumn: "SubscriptionTierId",
                keyValue: 1,
                column: "MonthlyAiAnalyses",
                value: 30);

            migrationBuilder.UpdateData(
                table: "SubscriptionTiers",
                keyColumn: "SubscriptionTierId",
                keyValue: 2,
                column: "MonthlyAiAnalyses",
                value: 150);

            migrationBuilder.UpdateData(
                table: "SubscriptionTiers",
                keyColumn: "SubscriptionTierId",
                keyValue: 3,
                column: "MonthlyAiAnalyses",
                value: 500);

            migrationBuilder.CreateIndex(
                name: "IX_AiUsageLogs_CoachId_CreatedAt",
                table: "AiUsageLogs",
                columns: new[] { "CoachId", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AiUsageLogs");

            migrationBuilder.DropColumn(
                name: "MonthlyAiAnalyses",
                table: "SubscriptionTiers");
        }
    }
}
