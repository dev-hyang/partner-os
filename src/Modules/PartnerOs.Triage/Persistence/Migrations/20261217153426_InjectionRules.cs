using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PartnerOs.Triage.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InjectionRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "injection_rules",
                schema: "triage",
                table: "classifications",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "injection_rules",
                schema: "triage",
                table: "classifications");
        }
    }
}
