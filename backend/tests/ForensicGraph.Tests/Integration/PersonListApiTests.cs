using System.Net.Http.Json;
using System.Text.Json;

namespace ForensicGraph.Tests.Integration;

/// <summary>
/// <c>GET /api/persons</c> tells namesakes apart: each item carries the number of
/// the person's events and the most recent one.
/// </summary>
public sealed class PersonListApiTests : IClassFixture<SecurityIntegrationTests.Sessions>
{
    private readonly SecurityIntegrationTests.Sessions _s;

    public PersonListApiTests(SecurityIntegrationTests.Sessions sessions)
    {
        _s = sessions;
    }

    [SkippableFact]
    public async Task List_items_carry_event_count_and_last_event()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        var lastName = $"Namesake{Guid.NewGuid():N}"[..20];
        var busy = await CreatePersonAsync(lastName);
        var idle = await CreatePersonAsync(lastName);
        var older = await CreateEventAsync("Older burglary", DateTime.UtcNow.AddDays(-30), "Masarykova 1, Brno");
        var newer = await CreateEventAsync("Newer burglary", DateTime.UtcNow.AddDays(-2), "Hlavní 5, Ostrava");
        await PostOkAsync($"/api/events/{older}/persons", new { personId = busy, role = "suspect" });
        await PostOkAsync($"/api/events/{older}/persons", new { personId = busy, role = "witness" });
        await PostOkAsync($"/api/events/{newer}/persons", new { personId = busy, role = "victim" });

        var page = await _s.Viewer.Http.GetFromJsonAsync<JsonElement>($"/api/persons?q=Jan {lastName}");
        var items = page.GetProperty("items").EnumerateArray()
            .ToDictionary(i => i.GetProperty("id").GetGuid());

        Assert.Equal(2, items.Count);
        Assert.Equal(2, items[busy].GetProperty("eventCount").GetInt32());
        var last = items[busy].GetProperty("lastEvent");
        Assert.Equal(newer, last.GetProperty("id").GetGuid());
        Assert.Equal("Newer burglary", last.GetProperty("title").GetString());
        Assert.Equal("Hlavní 5, Ostrava", last.GetProperty("address").GetString());
        Assert.Equal(0, items[idle].GetProperty("eventCount").GetInt32());
        Assert.False(items[idle].TryGetProperty("lastEvent", out _));
    }

    private async Task<Guid> CreatePersonAsync(string lastName)
    {
        var response = await _s.Analyst.PostAsync("/api/persons", new { firstName = "Jan", lastName });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private async Task<Guid> CreateEventAsync(string title, DateTime occurredAt, string address)
    {
        var response = await _s.Analyst.PostAsync("/api/events", new
        {
            title,
            eventType = "burglary",
            description = "Created by an integration test.",
            occurredAt,
            severity = 2,
            address,
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private async Task PostOkAsync(string url, object body) =>
        (await _s.Analyst.PostAsync(url, body)).EnsureSuccessStatusCode();
}
