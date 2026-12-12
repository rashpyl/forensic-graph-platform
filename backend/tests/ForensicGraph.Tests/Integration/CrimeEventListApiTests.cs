using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ForensicGraph.Tests.Integration;

/// <summary>
/// End-to-end checks of the <c>GET /api/events</c> filters that are translated to SQL.
/// </summary>
public sealed class CrimeEventListApiTests : IClassFixture<SecurityIntegrationTests.Sessions>
{
    // A date window far before the seeded demo events, so only this test's events match.
    private const string Window = "from=2001-01-01T00:00:00Z&to=2001-12-31T00:00:00Z";

    private readonly SecurityIntegrationTests.Sessions _s;

    public CrimeEventListApiTests(SecurityIntegrationTests.Sessions sessions)
    {
        _s = sessions;
    }

    [SkippableFact]
    public async Task Filters_by_one_or_more_event_types()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        var theft = await CreateEventAsync("theft");
        var fraud = await CreateEventAsync("fraud");
        var assault = await CreateEventAsync("assault");

        var all = await ListAsync(Window);
        var oneType = await ListAsync($"{Window}&types=theft");
        var twoTypes = await ListAsync($"{Window}&types=theft&types=drugOffense&types=fraud");
        var unknown = await _s.Viewer.GetAsync($"/api/events?{Window}&types=notAType");

        Assert.Equal(new[] { assault, fraud, theft }.OrderBy(x => x), all.OrderBy(x => x));
        Assert.Equal(new[] { theft }, oneType);
        Assert.Equal(new[] { fraud, theft }.OrderBy(x => x), twoTypes.OrderBy(x => x));
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
    }

    [SkippableFact]
    public async Task Map_points_return_every_event_without_paging()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        const string window = "from=2002-01-01T00:00:00Z&to=2002-12-31T00:00:00Z";
        var created = new List<Guid>();
        for (var i = 0; i < 250; i++)
        {
            // About 1 km apart in the South Atlantic: far from the demo data, one location each.
            created.Add(await CreateEventAsync(
                i % 2 == 0 ? "theft" : "fraud",
                new DateTime(2002, 6, 1, 12, 0, 0, DateTimeKind.Utc).AddMinutes(i),
                latitude: -40 - i * 0.01,
                longitude: -20));
        }

        var all = await _s.Viewer.Http.GetFromJsonAsync<JsonElement>($"/api/events/map-points?{window}");
        var thefts = await _s.Viewer.Http.GetFromJsonAsync<JsonElement>($"/api/events/map-points?{window}&types=theft");

        var ids = all.GetProperty("items").EnumerateArray().Select(p => p.GetProperty("id").GetGuid()).ToArray();
        Assert.Equal(created.OrderBy(x => x), ids.OrderBy(x => x));
        Assert.False(all.GetProperty("truncated").GetBoolean());
        Assert.Equal(125, thefts.GetProperty("items").GetArrayLength());
        var first = all.GetProperty("items")[0];
        Assert.Equal(created[^1], first.GetProperty("id").GetGuid());
        Assert.Equal("fraud", first.GetProperty("eventType").GetString());
        Assert.Equal(-40 - 249 * 0.01, first.GetProperty("latitude").GetDouble(), 6);
    }

    private Task<Guid> CreateEventAsync(string eventType) =>
        CreateEventAsync(eventType, new DateTime(2001, 6, 1, 12, 0, 0, DateTimeKind.Utc), null, null);

    private async Task<Guid> CreateEventAsync(
        string eventType, DateTime occurredAt, double? latitude, double? longitude)
    {
        var response = await _s.Analyst.PostAsync("/api/events", new
        {
            title = $"Filter test {eventType}",
            eventType,
            description = "Created by an integration test.",
            occurredAt,
            severity = 2,
            latitude,
            longitude,
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private async Task<Guid[]> ListAsync(string query)
    {
        var page = await _s.Viewer.Http.GetFromJsonAsync<JsonElement>($"/api/events?{query}");
        return page.GetProperty("items").EnumerateArray().Select(e => e.GetProperty("id").GetGuid()).ToArray();
    }
}
