using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PartnerOs.Access.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SettingsHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "restored_from",
                schema: "access",
                table: "settings_versions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "source_revision",
                schema: "access",
                table: "settings_versions",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "restored_from",
                schema: "access",
                table: "settings_versions");

            migrationBuilder.DropColumn(
                name: "source_revision",
                schema: "access",
                table: "settings_versions");
        }
    }
}
