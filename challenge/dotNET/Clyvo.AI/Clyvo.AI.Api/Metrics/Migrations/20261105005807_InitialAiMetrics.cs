using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Clyvo.AI.Api.Metrics.Migrations
{
    /// <inheritdoc />
    public partial class InitialAiMetrics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ai_executions",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    model = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    state = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    duration_ms = table.Column<long>(type: "INTEGER", nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_executions", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ai_executions_state_created_at_utc",
                table: "ai_executions",
                columns: new[] { "state", "created_at_utc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ai_executions");
        }
    }
}
