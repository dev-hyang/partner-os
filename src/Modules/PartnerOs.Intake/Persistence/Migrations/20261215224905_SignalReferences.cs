using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PartnerOs.Intake.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SignalReferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<string>>(
                name: "mentioned_references",
                schema: "intake",
                table: "signals",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'::text[]");

            migrationBuilder.AddColumn<List<string>>(
                name: "own_references",
                schema: "intake",
                table: "signals",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'::text[]");

            migrationBuilder.CreateIndex(
                name: "ix_signals_mentioned_references",
                schema: "intake",
                table: "signals",
                column: "mentioned_references")
                .Annotation("Npgsql:IndexMethod", "gin");

            migrationBuilder.CreateIndex(
                name: "ix_signals_own_references",
                schema: "intake",
                table: "signals",
                column: "own_references")
                .Annotation("Npgsql:IndexMethod", "gin");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_signals_mentioned_references",
                schema: "intake",
                table: "signals");

            migrationBuilder.DropIndex(
                name: "ix_signals_own_references",
                schema: "intake",
                table: "signals");

            migrationBuilder.DropColumn(
                name: "mentioned_references",
                schema: "intake",
                table: "signals");

            migrationBuilder.DropColumn(
                name: "own_references",
                schema: "intake",
                table: "signals");
        }
    }
}
