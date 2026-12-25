using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoachingApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAdherentSpace : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AdherentNote",
                table: "ScheduledWorkoutSessions",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CompletedAt",
                table: "ScheduledWorkoutSessions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DurationMinutes",
                table: "ScheduledWorkoutSessions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Effort",
                table: "ScheduledWorkoutSessions",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GoogleSubject",
                table: "Adherents",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ExerciseSetLogs",
                columns: table => new
                {
                    ExerciseSetLogId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ScheduledWorkoutSessionId = table.Column<int>(type: "int", nullable: false),
                    ExerciseTemplateId = table.Column<int>(type: "int", nullable: false),
                    ExerciseName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ExerciseOrder = table.Column<int>(type: "int", nullable: false),
                    SetNumber = table.Column<int>(type: "int", nullable: false),
                    WeightKg = table.Column<decimal>(type: "decimal(6,2)", nullable: true),
                    Reps = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExerciseSetLogs", x => x.ExerciseSetLogId);
                    table.ForeignKey(
                        name: "FK_ExerciseSetLogs_ScheduledWorkoutSessions_ScheduledWorkoutSessionId",
                        column: x => x.ScheduledWorkoutSessionId,
                        principalTable: "ScheduledWorkoutSessions",
                        principalColumn: "ScheduledWorkoutSessionId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Adherents_GoogleSubject",
                table: "Adherents",
                column: "GoogleSubject",
                unique: true,
                filter: "[GoogleSubject] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ExerciseSetLogs_ScheduledWorkoutSessionId",
                table: "ExerciseSetLogs",
                column: "ScheduledWorkoutSessionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ExerciseSetLogs");

            migrationBuilder.DropIndex(
                name: "IX_Adherents_GoogleSubject",
                table: "Adherents");

            migrationBuilder.DropColumn(
                name: "AdherentNote",
                table: "ScheduledWorkoutSessions");

            migrationBuilder.DropColumn(
                name: "CompletedAt",
                table: "ScheduledWorkoutSessions");

            migrationBuilder.DropColumn(
                name: "DurationMinutes",
                table: "ScheduledWorkoutSessions");

            migrationBuilder.DropColumn(
                name: "Effort",
                table: "ScheduledWorkoutSessions");

            migrationBuilder.DropColumn(
                name: "GoogleSubject",
                table: "Adherents");
        }
    }
}
