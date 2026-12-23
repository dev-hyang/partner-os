using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PartnerOs.Scheduling.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ScheduleVersions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_scan_schedules_workspace_id_name",
                schema: "scheduling",
                table: "scan_schedules");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "active_from",
                schema: "scheduling",
                table: "scan_schedules",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            // Existing schedules keep the position they fire from: the last fire, or the last change before the first one.
            migrationBuilder.Sql("UPDATE scheduling.scan_schedules SET active_from = COALESCE(last_fired_at, updated_at);");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "deleted_at",
                schema: "scheduling",
                table: "scan_schedules",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "schedule_revision",
                schema: "scheduling",
                table: "scan_runs",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "schedule_states",
                schema: "scheduling",
                columns: table => new
                {
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    paused_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    paused_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    resumed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_schedule_states", x => x.workspace_id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_scan_schedules_workspace_id_name",
                schema: "scheduling",
                table: "scan_schedules",
                columns: new[] { "workspace_id", "name" },
                unique: true,
                filter: "deleted_at IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "schedule_states",
                schema: "scheduling");

            migrationBuilder.DropIndex(
                name: "ix_scan_schedules_workspace_id_name",
                schema: "scheduling",
                table: "scan_schedules");

            migrationBuilder.DropColumn(
                name: "active_from",
                schema: "scheduling",
                table: "scan_schedules");

            migrationBuilder.DropColumn(
                name: "deleted_at",
                schema: "scheduling",
                table: "scan_schedules");

            migrationBuilder.DropColumn(
                name: "schedule_revision",
                schema: "scheduling",
                table: "scan_runs");

            migrationBuilder.CreateIndex(
                name: "ix_scan_schedules_workspace_id_name",
                schema: "scheduling",
                table: "scan_schedules",
                columns: new[] { "workspace_id", "name" },
                unique: true);
        }
    }
}
