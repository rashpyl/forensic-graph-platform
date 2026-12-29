using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ForensicGraph.Tests.Integration;

/// <summary>
/// The statistics module and the case of an event against the real HTTP pipeline and
/// PostgreSQL. Other tests share the database, so event counts are checked in a period of
/// 1990 that only this class uses, and network figures only for consistency.
/// </summary>
public sealed class AnalysisApiTests : IClassFixture<SecurityIntegrationTests.Sessions>
{
    private readonly SecurityIntegrationTests.Sessions _s;

    public AnalysisApiTests(SecurityIntegrationTests.Sessions sessions)
    {
        _s = sessions;
    }

    [SkippableFact]
    public async Task Statistics_count_the_events_of_the_period()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        await CreateEventAsync("burglary", 4, new DateTime(1990, 1, 5, 10, 0, 0, DateTimeKind.Utc), 49.0, 14.0);
        await CreateEventAsync("burglary", 2, new DateTime(1990, 1, 20, 10, 0, 0, DateTimeKind.Utc), 49.0, 14.0);
        await CreateEventAsync("theft", 2, new DateTime(1990, 3, 2, 10, 0, 0, DateTimeKind.Utc), 49.0, 14.0);
        await CreateEventAsync("theft", 1, new DateTime(1990, 3, 9, 10, 0, 0, DateTimeKind.Utc), 49.5, 14.5);

        var s = await _s.Viewer.Http.GetFromJsonAsync<JsonElement>(
            "/api/statistics?from=1990-01-01T00:00:00Z&to=1990-04-01T00:00:00Z");

        Assert.Equal(4, s.GetProperty("totals").GetProperty("events").GetInt32());
        Assert.Equal(
            new[] { ("theft", 2), ("burglary", 2) }, // a tie: in the order of the EventType enum
            s.GetProperty("byType").EnumerateArray().Select(t => (t.GetProperty("type").GetString()!, t.GetProperty("count").GetInt32())));
        Assert.Equal(
            new[] { (1, 1), (2, 2), (4, 1) },
            s.GetProperty("bySeverity").EnumerateArray().Select(t => (t.GetProperty("severity").GetInt32(), t.GetProperty("count").GetInt32())));
        Assert.Equal(
            new[] { ("1990-01-01", 2), ("1990-02-01", 0), ("1990-03-01", 2) },
            s.GetProperty("monthly").EnumerateArray().Select(m => (m.GetProperty("month").GetString()!, m.GetProperty("count").GetInt32())));
        var hotspot = s.GetProperty("hotspots")[0];
        Assert.Equal(3, hotspot.GetProperty("events").GetInt32());
        Assert.Equal("burglary", hotspot.GetProperty("topType").GetString());

        var c = s.GetProperty("components");
        Assert.Equal(c.GetProperty("nodes").GetInt32(), c.GetProperty("sizes").EnumerateArray().Sum(x => x.GetProperty("nodes").GetInt32()));
        Assert.True(c.GetProperty("largest").GetInt32() >= 1);
    }

    [SkippableFact]
    public async Task Statistics_reject_an_empty_period_and_anonymous_users()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");

        var reversed = await _s.Viewer.GetAsync("/api/statistics?from=1990-02-01T00:00:00Z&to=1990-01-01T00:00:00Z");
        using var anonymous = _s.Factory.CreateClient();
        var noSession = await anonymous.GetAsync("/api/statistics");

        Assert.Equal(HttpStatusCode.BadRequest, reversed.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, noSession.StatusCode);
    }

    [SkippableFact]
    public async Task Case_holds_the_events_joined_by_links_directly_or_through_others()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        var day = new DateTime(1991, 5, 1, 8, 30, 0, DateTimeKind.Utc);
        var e = new Guid[6];
        for (var i = 0; i < e.Length; i++)
        {
            e[i] = await CreateEventAsync("harassment", 3, day.AddDays(5 - i), 49.0 + i * 0.01, 14.0);
        }

        // e0→e1, e2→e1, e2→e3 form one case; e4→e5 another.
        foreach (var (from, to) in new[] { (0, 1), (2, 1), (2, 3), (4, 5) })
        {
            (await _s.Analyst.PostAsync($"/api/events/{e[from]}/links", new { toEventId = e[to], note = "Same caller." }))
                .EnsureSuccessStatusCode();
        }

        var c = await _s.Viewer.Http.GetFromJsonAsync<JsonElement>($"/api/events/{e[3]}/case");
        var alone = await _s.Viewer.Http.GetFromJsonAsync<JsonElement>($"/api/events/{e[4]}/case");
        var missing = await _s.Viewer.GetAsync($"/api/events/{Guid.NewGuid()}/case");

        // Oldest first: e3 happened earliest.
        Assert.Equal(new[] { e[3], e[2], e[1], e[0] }, c.GetProperty("events").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()));
        Assert.Equal(3, c.GetProperty("links").GetInt32());
        Assert.False(c.GetProperty("truncated").GetBoolean());
        Assert.Equal(49.03, c.GetProperty("events")[0].GetProperty("latitude").GetDouble(), 3);
        Assert.Equal(new[] { e[5], e[4] }, alone.GetProperty("events").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    private async Task<Guid> CreateEventAsync(string type, int severity, DateTime occurredAt, double latitude, double longitude)
    {
        var response = await _s.Analyst.PostAsync("/api/events", new
        {
            title = $"{type} {occurredAt:yyyy-MM-dd}",
            eventType = type,
            description = "Created by an integration test.",
            occurredAt,
            severity,
            latitude,
            longitude,
            address = $"Test street {latitude:F2}",
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
}
