using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ForensicGraph.Tests.Integration;

/// <summary>
/// End-to-end check of <c>/api/locations/{id}</c>: events created close to each
/// other through the API end up at the same place.
/// </summary>
public sealed class LocationApiTests : IClassFixture<SecurityIntegrationTests.Sessions>
{
    private readonly SecurityIntegrationTests.Sessions _s;

    public LocationApiTests(SecurityIntegrationTests.Sessions sessions)
    {
        _s = sessions;
    }

    [SkippableFact]
    public async Task Events_20_m_apart_are_returned_at_one_location()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        // A spot in the Atlantic, so the seeded demo events are far away.
        var first = await CreateEventAsync("First", 10.0, -30.0, DateTime.UtcNow.AddDays(-3));
        var second = await CreateEventAsync("Second", 10.00018, -30.0, DateTime.UtcNow.AddDays(-1));
        Assert.Equal(first.LocationId, second.LocationId);

        var location = await _s.Viewer.Http.GetFromJsonAsync<JsonElement>($"/api/locations/{first.LocationId}");
        var events = location.GetProperty("events").EnumerateArray()
            .Select(e => e.GetProperty("id").GetGuid())
            .ToArray();
        var missing = await _s.Viewer.GetAsync($"/api/locations/{Guid.NewGuid()}");

        Assert.Equal(new[] { second.Id, first.Id }, events);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    private async Task<(Guid Id, Guid LocationId)> CreateEventAsync(
        string title, double latitude, double longitude, DateTime occurredAt)
    {
        var response = await _s.Analyst.PostAsync("/api/events", new
        {
            title,
            eventType = "theft",
            description = "Created by an integration test.",
            occurredAt,
            severity = 2,
            latitude,
            longitude,
        });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return (body.GetProperty("id").GetGuid(), body.GetProperty("locationId").GetGuid());
    }
}
