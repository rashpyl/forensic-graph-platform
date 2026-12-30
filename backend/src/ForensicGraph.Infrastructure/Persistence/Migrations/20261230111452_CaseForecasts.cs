using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ForensicGraph.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Adds the tables of the next-event forecast: <c>forecast_runs</c> and
    /// <c>case_forecasts</c>, filled by the batch job <c>ml/fgml/forecast/job.py</c> and only
    /// read by the application.
    /// </summary>
    public partial class CaseForecasts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "forecast_runs",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    computed_at = table.Column<DateTime>(type: "timestamptz", nullable: false),
                    as_of = table.Column<DateTime>(type: "timestamptz", nullable: false),
                    time_zone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    model_version = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    snapshots = table.Column<int>(type: "integer", nullable: false),
                    continued = table.Column<int>(type: "integer", nullable: false),
                    transitions = table.Column<int>(type: "integer", nullable: false),
                    cases = table.Column<int>(type: "integer", nullable: false),
                    coefficients = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_forecast_runs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "case_forecasts",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    event_ids = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    last_event_at = table.Column<DateTime>(type: "timestamptz", nullable: false),
                    probability7 = table.Column<double>(type: "double precision", nullable: false),
                    probability30 = table.Column<double>(type: "double precision", nullable: false),
                    details = table.Column<string>(type: "jsonb", nullable: false),
                    run_id = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_case_forecasts", x => x.id);
                    table.CheckConstraint("ck_case_forecasts_probabilities", "probability7 >= 0 AND probability7 <= 1 AND probability30 >= 0 AND probability30 <= 1");
                    table.ForeignKey(
                        name: "FK_case_forecasts_forecast_runs_run_id",
                        column: x => x.run_id,
                        principalTable: "forecast_runs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_case_forecasts_event_ids",
                table: "case_forecasts",
                column: "event_ids")
                .Annotation("Npgsql:IndexMethod", "gin");

            migrationBuilder.CreateIndex(
                name: "IX_case_forecasts_run_id",
                table: "case_forecasts",
                column: "run_id");

            migrationBuilder.CreateIndex(
                name: "ix_forecast_runs_computed_at",
                table: "forecast_runs",
                column: "computed_at");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "case_forecasts");

            migrationBuilder.DropTable(
                name: "forecast_runs");
        }
    }
}
