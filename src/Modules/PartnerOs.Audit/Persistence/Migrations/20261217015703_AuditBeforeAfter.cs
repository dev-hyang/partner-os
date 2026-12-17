using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PartnerOs.Audit.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AuditBeforeAfter : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "after",
                schema: "audit",
                table: "audit_events",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "before",
                schema: "audit",
                table: "audit_events",
                type: "jsonb",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "after",
                schema: "audit",
                table: "audit_events");

            migrationBuilder.DropColumn(
                name: "before",
                schema: "audit",
                table: "audit_events");
        }
    }
}
