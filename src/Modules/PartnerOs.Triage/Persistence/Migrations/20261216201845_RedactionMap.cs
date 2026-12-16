using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PartnerOs.Triage.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RedactionMap : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "secrets_shared",
                schema: "triage",
                table: "classifications",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "redaction_map",
                schema: "triage",
                columns: table => new
                {
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    value = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_redaction_map", x => new { x.workspace_id, x.token });
                });

            migrationBuilder.CreateTable(
                name: "secret_fingerprints",
                schema: "triage",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    signal_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    fingerprint = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_secret_fingerprints", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_secret_fingerprints_workspace_id_signal_key_fingerprint",
                schema: "triage",
                table: "secret_fingerprints",
                columns: new[] { "workspace_id", "signal_key", "fingerprint" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "redaction_map",
                schema: "triage");

            migrationBuilder.DropTable(
                name: "secret_fingerprints",
                schema: "triage");

            migrationBuilder.DropColumn(
                name: "secrets_shared",
                schema: "triage",
                table: "classifications");
        }
    }
}
