using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PartnerOs.Intake.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IdentifierTokens : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<string>>(
                name: "identifier_tokens",
                schema: "intake",
                table: "signals",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'::text[]");

            migrationBuilder.CreateIndex(
                name: "ix_signals_identifier_tokens",
                schema: "intake",
                table: "signals",
                column: "identifier_tokens")
                .Annotation("Npgsql:IndexMethod", "gin");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_signals_identifier_tokens",
                schema: "intake",
                table: "signals");

            migrationBuilder.DropColumn(
                name: "identifier_tokens",
                schema: "intake",
                table: "signals");
        }
    }
}
