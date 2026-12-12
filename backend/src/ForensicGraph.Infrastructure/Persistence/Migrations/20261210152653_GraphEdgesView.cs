using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ForensicGraph.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Adds the <c>graph_edges</c> view: every graph edge (person–event, event–event,
    /// event–location, person–person) listed in both directions, so the recursive
    /// neighbourhood and path queries walk a single relation.
    /// </summary>
    /// <remarks>
    /// <para>The view must change together with the schema of <c>event_persons</c>,
    /// <c>event_links</c>, <c>crime_events</c> and <c>person_associations</c>. EF Core
    /// does not track it, so a migration squash has to copy this SQL by hand, like the
    /// audit trigger.</para>
    /// <para>The branches deliberately have no <c>WHERE</c> or <c>GROUP BY</c>: only plain
    /// branches let PostgreSQL push the walk's <c>src_id = …</c> condition into each
    /// table's index (depth 3 on 50k events: 8 ms instead of 4.3 s). As a result a person
    /// with several roles in one event appears once per role, and events without a
    /// location give <c>locatedAt</c> rows with a NULL id. Readers use <c>DISTINCT</c>
    /// and skip NULL ids.</para>
    /// </remarks>
    public partial class GraphEdgesView : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
CREATE VIEW graph_edges AS
    -- person <-> event (one row per role)
    SELECT 'person'::text AS src_type, person_id AS src_id,
           'event'::text AS dst_type, crime_event_id AS dst_id,
           'involvedIn'::text AS edge_type
    FROM event_persons
    UNION ALL
    SELECT 'event', crime_event_id, 'person', person_id, 'involvedIn' FROM event_persons
    UNION ALL
    -- event <-> event
    SELECT 'event', from_event_id, 'event', to_event_id, 'linkedTo' FROM event_links
    UNION ALL
    SELECT 'event', to_event_id, 'event', from_event_id, 'linkedTo' FROM event_links
    UNION ALL
    -- event <-> location (NULL location_id for events without coordinates)
    SELECT 'event', id, 'location', location_id, 'locatedAt' FROM crime_events
    UNION ALL
    SELECT 'location', location_id, 'event', id, 'locatedAt' FROM crime_events
    UNION ALL
    -- person <-> person
    SELECT 'person', person_a_id, 'person', person_b_id, 'associatedWith' FROM person_associations
    UNION ALL
    SELECT 'person', person_b_id, 'person', person_a_id, 'associatedWith' FROM person_associations;
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW IF EXISTS graph_edges;");
        }
    }
}
