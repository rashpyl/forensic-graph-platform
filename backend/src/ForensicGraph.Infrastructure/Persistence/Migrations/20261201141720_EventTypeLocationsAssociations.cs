using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ForensicGraph.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Adds the event type, the <c>locations</c> node (<c>EVENT_LOCATED_AT</c>) and
    /// <c>person_associations</c> (<c>PERSON_ASSOCIATED_WITH_PERSON</c>). Existing data is
    /// migrated in place:
    /// <list type="bullet">
    ///   <item>the event type is derived from the title by keywords (English and Czech),
    ///         falling back to <c>Other</c>;</item>
    ///   <item>events with coordinates are grouped into locations by the same 50 m rule as
    ///         <c>CrimeEventService</c>: in creation order, each event joins the nearest
    ///         location within 50 m (bounding box, then haversine) or starts a new one.</item>
    /// </list>
    /// <see cref="Down"/> drops the new tables and columns; types, locations and
    /// associations are lost.
    /// </summary>
    public partial class EventTypeLocationsAssociations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "event_type",
                table: "crime_events",
                type: "int",
                nullable: false,
                defaultValue: 10);

            // The first matching group wins, so the more specific crimes come first
            // (a robbery is also a theft, a homicide usually also an assault).
            migrationBuilder.Sql("""
                UPDATE crime_events SET event_type = CASE
                    WHEN title ~* '\m(homicide|murder|kill|vražd|zavražd)' THEN 9
                    WHEN title ~* '\m(robber|robbed|mugg|hold-?up|loupež|přepaden)' THEN 3
                    WHEN title ~* '\m(burglar|break-?in|broke into|vloupán|vloupa)' THEN 2
                    WHEN title ~* '\m(theft|thief|stole|steal|pickpocket|shoplift|krádež|kradl|odciz)' THEN 1
                    WHEN title ~* '\m(assault|fight|attack|stab|injur|napaden|rvačk|ublížen)' THEN 4
                    WHEN title ~* '\m(drug|narcotic|cocaine|heroin|cannabis|marijuana|drog|narkot|pervitin)' THEN 5
                    WHEN title ~* '\m(fraud|scam|forger|embezzl|podvod|zpronever)' THEN 6
                    WHEN title ~* '\m(vandal|graffiti|sprej|poškoz)' THEN 7
                    WHEN title ~* '\m(disturbance|disorder|riot|dispute|nuisance|výtržn|rušení)' THEN 8
                    ELSE 10
                END;

                ALTER TABLE crime_events ALTER COLUMN event_type DROP DEFAULT;
                """);

            migrationBuilder.AddColumn<Guid>(
                name: "location_id",
                table: "crime_events",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "locations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    latitude = table.Column<double>(type: "double precision", nullable: false),
                    longitude = table.Column<double>(type: "double precision", nullable: false),
                    address = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_locations", x => x.id);
                    table.CheckConstraint("ck_locations_latitude", "latitude BETWEEN -90 AND 90");
                    table.CheckConstraint("ck_locations_longitude", "longitude BETWEEN -180 AND 180");
                });

            migrationBuilder.CreateTable(
                name: "person_associations",
                columns: table => new
                {
                    person_a_id = table.Column<Guid>(type: "uuid", nullable: false),
                    person_b_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<int>(type: "int", nullable: false),
                    confidence = table.Column<int>(type: "int", nullable: false),
                    note = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamptz", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamptz", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_person_associations", x => new { x.person_a_id, x.person_b_id });
                    table.CheckConstraint("ck_person_associations_confidence", "confidence BETWEEN 1 AND 5");
                    table.CheckConstraint("ck_person_associations_ordered_pair", "person_a_id < person_b_id");
                    table.ForeignKey(
                        name: "FK_person_associations_persons_person_a_id",
                        column: x => x.person_a_id,
                        principalTable: "persons",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_person_associations_persons_person_b_id",
                        column: x => x.person_b_id,
                        principalTable: "persons",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_crime_events_location_id",
                table: "crime_events",
                column: "location_id");

            migrationBuilder.CreateIndex(
                name: "ix_locations_latitude_longitude",
                table: "locations",
                columns: new[] { "latitude", "longitude" });

            migrationBuilder.CreateIndex(
                name: "ix_person_associations_person_b_id",
                table: "person_associations",
                column: "person_b_id");

            migrationBuilder.AddForeignKey(
                name: "FK_crime_events_locations_location_id",
                table: "crime_events",
                column: "location_id",
                principalTable: "locations",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // Same rule and formulas as Location.FindNearest / GeoMath; keep them in sync.
            migrationBuilder.Sql("""
                DO $$
                DECLARE
                    radius CONSTANT double precision := 50;
                    earth CONSTANT double precision := 6371008.8;
                    angular CONSTANT double precision := radius / earth;
                    d_lat CONSTANT double precision := degrees(radius / earth);
                    d_lon double precision;
                    ev RECORD;
                    loc_id uuid;
                BEGIN
                    FOR ev IN
                        SELECT id, latitude, longitude, address, created_at
                        FROM crime_events
                        WHERE latitude IS NOT NULL AND longitude IS NOT NULL
                        ORDER BY created_at, id
                    LOOP
                        -- Near a pole or the ±180° meridian, search the full longitude range.
                        IF abs(ev.latitude) + d_lat >= 90 OR sin(angular) >= cos(radians(ev.latitude)) THEN
                            d_lon := 360;
                        ELSE
                            d_lon := degrees(asin(sin(angular) / cos(radians(ev.latitude))));
                            IF ev.longitude - d_lon < -180 OR ev.longitude + d_lon > 180 THEN
                                d_lon := 360;
                            END IF;
                        END IF;

                        SELECT c.id INTO loc_id
                        FROM (
                            SELECT l.id, l.created_at,
                                   2 * earth * asin(least(1, sqrt(
                                       sin(radians(l.latitude - ev.latitude) / 2) ^ 2
                                       + cos(radians(ev.latitude)) * cos(radians(l.latitude))
                                         * sin(radians(l.longitude - ev.longitude) / 2) ^ 2))) AS meters
                            FROM locations l
                            WHERE l.latitude BETWEEN ev.latitude - d_lat AND ev.latitude + d_lat
                              AND (d_lon >= 360 OR l.longitude BETWEEN ev.longitude - d_lon AND ev.longitude + d_lon)
                        ) c
                        WHERE c.meters <= radius
                        ORDER BY c.meters, c.created_at
                        LIMIT 1;

                        IF loc_id IS NULL THEN
                            loc_id := gen_random_uuid();
                            INSERT INTO locations (id, latitude, longitude, address, created_at)
                            VALUES (loc_id, ev.latitude, ev.longitude, NULLIF(btrim(ev.address), ''), ev.created_at);
                        END IF;

                        UPDATE crime_events SET location_id = loc_id WHERE id = ev.id;
                    END LOOP;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_crime_events_locations_location_id",
                table: "crime_events");

            migrationBuilder.DropTable(
                name: "locations");

            migrationBuilder.DropTable(
                name: "person_associations");

            migrationBuilder.DropIndex(
                name: "ix_crime_events_location_id",
                table: "crime_events");

            migrationBuilder.DropColumn(
                name: "event_type",
                table: "crime_events");

            migrationBuilder.DropColumn(
                name: "location_id",
                table: "crime_events");
        }
    }
}
