using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PartnerOs.Scheduling.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RunExecution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_fired_at",
                schema: "scheduling",
                table: "scan_schedules",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<TimeSpan>(
                name: "look_back",
                schema: "scheduling",
                table: "scan_runs",
                type: "interval",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "scheduled_for",
                schema: "scheduling",
                table: "scan_runs",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "last_fired_at",
                schema: "scheduling",
                table: "scan_schedules");

            migrationBuilder.DropColumn(
                name: "look_back",
                schema: "scheduling",
                table: "scan_runs");

            migrationBuilder.DropColumn(
                name: "scheduled_for",
                schema: "scheduling",
                table: "scan_runs");
        }
    }
}
