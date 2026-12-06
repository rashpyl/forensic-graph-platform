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

    private async Task<Guid> CreateEventAsync(string eventType)
    {
        var response = await _s.Analyst.PostAsync("/api/events", new
        {
            title = $"Filter test {eventType}",
            eventType,
            occurredAt = new DateTime(2001, 6, 1, 12, 0, 0, DateTimeKind.Utc),
            severity = 2,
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
