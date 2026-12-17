using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoachingApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RaiseAiQuotas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "SubscriptionTiers",
                keyColumn: "SubscriptionTierId",
                keyValue: 1,
                column: "MonthlyAiAnalyses",
                value: 100);

            migrationBuilder.UpdateData(
                table: "SubscriptionTiers",
                keyColumn: "SubscriptionTierId",
                keyValue: 2,
                column: "MonthlyAiAnalyses",
                value: 300);

            migrationBuilder.UpdateData(
                table: "SubscriptionTiers",
                keyColumn: "SubscriptionTierId",
                keyValue: 3,
                column: "MonthlyAiAnalyses",
                value: 1000);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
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
        }
    }
}
