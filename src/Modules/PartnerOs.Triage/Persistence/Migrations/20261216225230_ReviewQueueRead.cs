using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PartnerOs.Triage.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReviewQueueRead : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "signal_key",
                schema: "triage",
                table: "classifications",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "source",
                schema: "triage",
                table: "classifications",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "urgency_rank",
                schema: "triage",
                table: "candidates",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Backfill: the rank follows the stored urgency (Candidate.Rank).
            migrationBuilder.Sql(
                "UPDATE triage.candidates SET urgency_rank = CASE urgency WHEN 'low' THEN 1 WHEN 'normal' THEN 2 " +
                "WHEN 'high' THEN 3 WHEN 'critical' THEN 4 ELSE 0 END;");

            migrationBuilder.CreateIndex(
                name: "ix_candidates_workspace_id_urgency_rank_updated_at",
                schema: "triage",
                table: "candidates",
                columns: new[] { "workspace_id", "urgency_rank", "updated_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_candidates_workspace_id_urgency_rank_updated_at",
                schema: "triage",
                table: "candidates");

            migrationBuilder.DropColumn(
                name: "signal_key",
                schema: "triage",
                table: "classifications");

            migrationBuilder.DropColumn(
                name: "source",
                schema: "triage",
                table: "classifications");

            migrationBuilder.DropColumn(
                name: "urgency_rank",
                schema: "triage",
                table: "candidates");
        }
    }
}
