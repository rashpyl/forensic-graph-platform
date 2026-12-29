using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ForensicGraph.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Adds the tables of event-link prediction: <c>event_link_model_runs</c> and
    /// <c>event_link_suggestions</c>, filled by the batch job <c>ml/fgml/events/suggest.py</c>
    /// and only read by the application, and <c>dismissed_event_suggestions</c>, the pairs
    /// an analyst rejected (audited). Suggestions and dismissals go with their events (cascade).
    /// </summary>
    public partial class EventLinkSuggestions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dismissed_event_suggestions",
                columns: table => new
                {
                    event_a_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_b_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: true),
                    dismissed_by = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    dismissed_at = table.Column<DateTime>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dismissed_event_suggestions", x => new { x.event_a_id, x.event_b_id });
                    table.CheckConstraint("ck_dismissed_event_suggestions_ordered_pair", "event_a_id < event_b_id");
                    table.ForeignKey(
                        name: "FK_dismissed_event_suggestions_crime_events_event_a_id",
                        column: x => x.event_a_id,
                        principalTable: "crime_events",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_dismissed_event_suggestions_crime_events_event_b_id",
                        column: x => x.event_b_id,
                        principalTable: "crime_events",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "event_link_model_runs",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    computed_at = table.Column<DateTime>(type: "timestamptz", nullable: false),
                    model_version = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    training_positives = table.Column<int>(type: "integer", nullable: false),
                    training_negatives = table.Column<int>(type: "integer", nullable: false),
                    candidates = table.Column<int>(type: "integer", nullable: false),
                    suggestions = table.Column<int>(type: "integer", nullable: false),
                    coefficients = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_event_link_model_runs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "event_link_suggestions",
                columns: table => new
                {
                    event_a_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_b_id = table.Column<Guid>(type: "uuid", nullable: false),
                    probability = table.Column<double>(type: "double precision", nullable: false),
                    explanation = table.Column<string>(type: "jsonb", nullable: false),
                    model_run_id = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_event_link_suggestions", x => new { x.event_a_id, x.event_b_id });
                    table.CheckConstraint("ck_event_link_suggestions_ordered_pair", "event_a_id < event_b_id");
                    table.CheckConstraint("ck_event_link_suggestions_probability", "probability >= 0 AND probability <= 1");
                    table.ForeignKey(
                        name: "FK_event_link_suggestions_crime_events_event_a_id",
                        column: x => x.event_a_id,
                        principalTable: "crime_events",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_event_link_suggestions_crime_events_event_b_id",
                        column: x => x.event_b_id,
                        principalTable: "crime_events",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_event_link_suggestions_event_link_model_runs_model_run_id",
                        column: x => x.model_run_id,
                        principalTable: "event_link_model_runs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_dismissed_event_suggestions_event_b_id",
                table: "dismissed_event_suggestions",
                column: "event_b_id");

            migrationBuilder.CreateIndex(
                name: "ix_event_link_model_runs_computed_at",
                table: "event_link_model_runs",
                column: "computed_at");

            migrationBuilder.CreateIndex(
                name: "ix_event_link_suggestions_event_b_id",
                table: "event_link_suggestions",
                column: "event_b_id");

            migrationBuilder.CreateIndex(
                name: "IX_event_link_suggestions_model_run_id",
                table: "event_link_suggestions",
                column: "model_run_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dismissed_event_suggestions");

            migrationBuilder.DropTable(
                name: "event_link_suggestions");

            migrationBuilder.DropTable(
                name: "event_link_model_runs");
        }
    }
}
