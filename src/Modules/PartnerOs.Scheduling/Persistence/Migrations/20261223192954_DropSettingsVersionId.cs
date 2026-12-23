using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PartnerOs.Scheduling.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DropSettingsVersionId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The column was never written. Stop, rather than lose data, if a database disagrees.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM scheduling.scan_runs WHERE settings_version_id IS NOT NULL) THEN
                        RAISE EXCEPTION 'scheduling.scan_runs.settings_version_id holds values; not dropping it.';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropColumn(
                name: "settings_version_id",
                schema: "scheduling",
                table: "scan_runs");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "settings_version_id",
                schema: "scheduling",
                table: "scan_runs",
                type: "uuid",
                nullable: true);
        }
    }
}
