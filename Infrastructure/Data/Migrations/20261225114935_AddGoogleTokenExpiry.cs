using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GoogleIntegrationService.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGoogleTokenExpiry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "GoogleTokenExpiresAtUtc",
                table: "AppUsers",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GoogleTokenExpiresAtUtc",
                table: "AppUsers");
        }
    }
}
