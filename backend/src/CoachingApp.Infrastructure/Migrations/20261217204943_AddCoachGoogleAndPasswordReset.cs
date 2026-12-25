using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoachingApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCoachGoogleAndPasswordReset : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "GoogleSubject",
                table: "Coaches",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PasswordResetAttempts",
                table: "Coaches",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "PasswordResetCodeHash",
                table: "Coaches",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PasswordResetExpiry",
                table: "Coaches",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PasswordResetRequestedAt",
                table: "Coaches",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Coaches_GoogleSubject",
                table: "Coaches",
                column: "GoogleSubject",
                unique: true,
                filter: "[GoogleSubject] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Coaches_GoogleSubject",
                table: "Coaches");

            migrationBuilder.DropColumn(
                name: "GoogleSubject",
                table: "Coaches");

            migrationBuilder.DropColumn(
                name: "PasswordResetAttempts",
                table: "Coaches");

            migrationBuilder.DropColumn(
                name: "PasswordResetCodeHash",
                table: "Coaches");

            migrationBuilder.DropColumn(
                name: "PasswordResetExpiry",
                table: "Coaches");

            migrationBuilder.DropColumn(
                name: "PasswordResetRequestedAt",
                table: "Coaches");
        }
    }
}
