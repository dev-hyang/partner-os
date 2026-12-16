using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PartnerOs.Triage.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ClassifyAndGroup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "classifications",
                schema: "triage",
                columns: table => new
                {
                    signal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    queued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    classified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    model = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    prompt_version = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    is_request = table.Column<bool>(type: "boolean", nullable: true),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    urgency = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    service = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    summary = table.Column<string>(type: "character varying(280)", maxLength: 280, nullable: true),
                    injection = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    duplicate_of = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    input_tokens = table.Column<long>(type: "bigint", nullable: false),
                    output_tokens = table.Column<long>(type: "bigint", nullable: false),
                    cost_usd = table.Column<decimal>(type: "numeric(12,6)", precision: 12, scale: 6, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_classifications", x => x.signal_id);
                });

            migrationBuilder.CreateTable(
                name: "relations",
                schema: "triage",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    candidate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    related_ref = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    score = table.Column<double>(type: "double precision", nullable: true),
                    evidence = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_relations", x => x.id);
                    table.ForeignKey(
                        name: "fk_relations_candidates_candidate_id",
                        column: x => x.candidate_id,
                        principalSchema: "triage",
                        principalTable: "candidates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_candidates_signal_ids",
                schema: "triage",
                table: "candidates",
                column: "signal_ids")
                .Annotation("Npgsql:IndexMethod", "gin");

            migrationBuilder.CreateIndex(
                name: "ix_classifications_workspace_id_classified_at",
                schema: "triage",
                table: "classifications",
                columns: new[] { "workspace_id", "classified_at" });

            migrationBuilder.CreateIndex(
                name: "ix_classifications_workspace_id_status_queued_at",
                schema: "triage",
                table: "classifications",
                columns: new[] { "workspace_id", "status", "queued_at" });

            migrationBuilder.CreateIndex(
                name: "ix_relations_candidate_id_kind_related_ref",
                schema: "triage",
                table: "relations",
                columns: new[] { "candidate_id", "kind", "related_ref" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_relations_workspace_id",
                schema: "triage",
                table: "relations",
                column: "workspace_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "classifications",
                schema: "triage");

            migrationBuilder.DropTable(
                name: "relations",
                schema: "triage");

            migrationBuilder.DropIndex(
                name: "ix_candidates_signal_ids",
                schema: "triage",
                table: "candidates");
        }
    }
}
