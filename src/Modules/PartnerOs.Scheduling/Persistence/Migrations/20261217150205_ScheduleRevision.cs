using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PartnerOs.Scheduling.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ScheduleRevision : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "revision",
                schema: "scheduling",
                table: "scan_schedules",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "revision",
                schema: "scheduling",
                table: "scan_schedules");
        }
    }
}
