using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ForensicGraph.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Adds <c>dismissed_suggestions</c>: pairs of persons whose suggested association an
    /// analyst has rejected, so they are not suggested again. Suggestions themselves are
    /// computed on request and never stored. One row per unordered pair, like
    /// <c>person_associations</c>; rows go with either person (cascade).
    /// </summary>
    public partial class DismissedSuggestions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dismissed_suggestions",
                columns: table => new
                {
                    person_a_id = table.Column<Guid>(type: "uuid", nullable: false),
                    person_b_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: true),
                    dismissed_by = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    dismissed_at = table.Column<DateTime>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dismissed_suggestions", x => new { x.person_a_id, x.person_b_id });
                    table.CheckConstraint("ck_dismissed_suggestions_ordered_pair", "person_a_id < person_b_id");
                    table.ForeignKey(
                        name: "FK_dismissed_suggestions_persons_person_a_id",
                        column: x => x.person_a_id,
                        principalTable: "persons",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_dismissed_suggestions_persons_person_b_id",
                        column: x => x.person_b_id,
                        principalTable: "persons",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_dismissed_suggestions_person_b_id",
                table: "dismissed_suggestions",
                column: "person_b_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dismissed_suggestions");
        }
    }
}
