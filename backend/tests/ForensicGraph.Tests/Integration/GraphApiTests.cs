using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ForensicGraph.Tests.Integration;

/// <summary>
/// <c>/api/graph/neighborhood</c> on a small known graph against PostgreSQL: nodes by
/// depth, collapsed edges, a cycle, errors and access.
/// </summary>
public sealed class GraphApiTests : IClassFixture<SecurityIntegrationTests.Sessions>
{
    private readonly SecurityIntegrationTests.Sessions _s;

    public GraphApiTests(SecurityIntegrationTests.Sessions sessions)
    {
        _s = sessions;
    }

    [SkippableFact]
    public async Task Neighborhood_grows_with_depth_without_walking_back()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        var g = await CreateGraphAsync();

        var depth1 = await NeighborhoodAsync(g.First, 1);
        var depth2 = await NeighborhoodAsync(g.First, 2);
        var depth3 = await NeighborhoodAsync(g.First, 3);

        Assert.Equal(Sorted(g.First, g.Anna, g.Place), NodeIds(depth1));
        Assert.Equal(Sorted(g.First, g.Anna, g.Place, g.Second, g.Petr), NodeIds(depth2));
        Assert.Equal(Sorted(g.First, g.Anna, g.Place, g.Second, g.Petr, g.Third), NodeIds(depth3));
        Assert.False(depth3.GetProperty("truncated").GetBoolean());

        var edges = depth3.GetProperty("edges").EnumerateArray().ToList();
        var involved = edges.Single(e => e.GetProperty("id").GetString() == $"involvedIn:{g.Anna}|{g.First}");
        Assert.Equal(["suspect", "witness"],
            involved.GetProperty("roles").EnumerateArray().Select(r => r.GetString()!).ToArray());
        Assert.Single(edges, e => e.GetProperty("type").GetString() == "linkedTo");
        Assert.Equal(5, edges.Count);
    }

    [SkippableFact]
    public async Task Path_is_found_within_max_depth_only()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        var g = await CreateGraphAsync();

        var path = await _s.Viewer.Http.GetFromJsonAsync<JsonElement>(
            $"/api/graph/path?from={g.Petr}&to={g.Third}&maxDepth=4");
        var tooShort = await _s.Viewer.Http.GetFromJsonAsync<JsonElement>(
            $"/api/graph/path?from={g.Petr}&to={g.Third}&maxDepth=2");

        Assert.True(path.GetProperty("found").GetBoolean());
        Assert.Equal([g.Petr, g.Anna, g.Second, g.Third],
            path.GetProperty("nodes").EnumerateArray().Select(n => n.GetProperty("id").GetString()!).ToArray());
        Assert.Equal(["associatedWith", "involvedIn", "linkedTo"],
            path.GetProperty("edges").EnumerateArray().Select(e => e.GetProperty("type").GetString()!).Order().ToArray());
        Assert.False(tooShort.GetProperty("found").GetBoolean());
        Assert.Empty(tooShort.GetProperty("nodes").EnumerateArray());
    }

    [SkippableFact]
    public async Task Path_can_skip_places_and_officers()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        var (latitude, longitude) = (-55 + Random.Shared.NextDouble(), 150 + Random.Shared.NextDouble());
        var (x, place) = await CreateEventAsync("X", latitude, longitude);
        var (y, _) = await CreateEventAsync("Y", latitude, longitude);
        var (z, _) = await CreateEventAsync("Z", null, null);
        var olga = await CreatePersonAsync("Olga");
        var pavel = await CreatePersonAsync("Pavel");
        await PostOkAsync($"/api/events/{x}/persons", new { personId = olga, role = "officer" });
        await PostOkAsync($"/api/events/{z}/persons", new { personId = olga, role = "officer" });
        await PostOkAsync($"/api/events/{x}/persons", new { personId = pavel, role = "officer" });
        await PostOkAsync($"/api/events/{z}/persons", new { personId = pavel, role = "suspect" });

        var viaPlace = await PathAsync($"event:{x}", $"event:{y}", ignore: false);
        var withoutPlace = await PathAsync($"event:{x}", $"event:{y}", ignore: true);
        var withoutOfficer = await PathAsync($"event:{x}", $"event:{z}", ignore: true);
        var fromOfficer = await PathAsync($"person:{olga}", $"event:{x}", ignore: true);

        Assert.Equal([$"event:{x}", $"location:{place}", $"event:{y}"], PathIds(viaPlace));
        Assert.False(withoutPlace.GetProperty("found").GetBoolean());
        Assert.Equal([$"event:{x}", $"person:{pavel}", $"event:{z}"], PathIds(withoutOfficer));
        Assert.Equal([$"person:{olga}", $"event:{x}"], PathIds(fromOfficer));
    }

    [SkippableFact]
    public async Task Bad_input_unknown_node_and_access()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        var g = await CreateGraphAsync();

        var tooDeep = await _s.Viewer.GetAsync($"/api/graph/neighborhood?node={g.First}&depth=4");
        var malformed = await _s.Viewer.GetAsync("/api/graph/neighborhood?node=crime:1");
        var unknown = await _s.Viewer.GetAsync($"/api/graph/neighborhood?node=person:{Guid.NewGuid()}");
        var anonymous = await _s.Factory.Anonymous().GetAsync($"/api/graph/neighborhood?node={g.First}");
        var viewer = await _s.Viewer.GetAsync($"/api/graph/neighborhood?node={g.First}");
        var pathTooDeep = await _s.Viewer.GetAsync($"/api/graph/path?from={g.First}&to={g.Petr}&maxDepth=7");
        var pathUnknown = await _s.Viewer.GetAsync($"/api/graph/path?from={g.First}&to=event:{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.BadRequest, tooDeep.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.OK, viewer.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, pathTooDeep.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, pathUnknown.StatusCode);
    }

    private sealed record Graph(string First, string Second, string Third, string Place, string Anna, string Petr);

    private async Task<Graph> CreateGraphAsync()
    {
        // The Southern Ocean with a random offset: no other test event lands within 50 m.
        var (first, place) = await CreateEventAsync("First", -55 + Random.Shared.NextDouble(), 150 + Random.Shared.NextDouble());
        var (second, _) = await CreateEventAsync("Second", null, null);
        var (third, _) = await CreateEventAsync("Third", null, null);
        var anna = await CreatePersonAsync("Anna");
        var petr = await CreatePersonAsync("Petr");

        await PostOkAsync($"/api/events/{first}/persons", new { personId = anna, role = "suspect" });
        await PostOkAsync($"/api/events/{first}/persons", new { personId = anna, role = "witness" });
        await PostOkAsync($"/api/events/{second}/persons", new { personId = anna, role = "suspect" });
        await PostOkAsync($"/api/events/{second}/links", new { toEventId = third, note = "Same car" });
        // The same link the other way round is refused, so the graph has one edge per pair.
        var reverse = await _s.Analyst.PostAsync($"/api/events/{third}/links", new { toEventId = second });
        Assert.Equal(HttpStatusCode.Conflict, reverse.StatusCode);
        await PostOkAsync($"/api/persons/{anna}/associations", new { otherPersonId = petr, type = "accomplice", confidence = 4 });

        return new Graph($"event:{first}", $"event:{second}", $"event:{third}",
            $"location:{place}", $"person:{anna}", $"person:{petr}");
    }

    private async Task<(Guid Id, Guid? LocationId)> CreateEventAsync(string title, double? latitude, double? longitude)
    {
        var response = await _s.Analyst.PostAsync("/api/events", new
        {
            title,
            eventType = "theft",
            description = "Created by an integration test.",
            occurredAt = DateTime.UtcNow.AddDays(-1),
            severity = 2,
            latitude,
            longitude,
        });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return (body.GetProperty("id").GetGuid(),
            body.TryGetProperty("locationId", out var location) ? location.GetGuid() : null);
    }

    private async Task<Guid> CreatePersonAsync(string firstName)
    {
        var response = await _s.Analyst.PostAsync("/api/persons", new { firstName, lastName = "Graph" });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private async Task PostOkAsync(string url, object body) =>
        (await _s.Analyst.PostAsync(url, body)).EnsureSuccessStatusCode();

    private Task<JsonElement> NeighborhoodAsync(string node, int depth) =>
        _s.Viewer.Http.GetFromJsonAsync<JsonElement>($"/api/graph/neighborhood?node={node}&depth={depth}");

    private Task<JsonElement> PathAsync(string from, string to, bool ignore) =>
        _s.Viewer.Http.GetFromJsonAsync<JsonElement>(
            $"/api/graph/path?from={from}&to={to}&maxDepth=6&ignorePlacesAndOfficers={(ignore ? "true" : "false")}");

    private static string[] PathIds(JsonElement path) =>
        path.GetProperty("nodes").EnumerateArray().Select(n => n.GetProperty("id").GetString()!).ToArray();

    private static string[] NodeIds(JsonElement graph) =>
        graph.GetProperty("nodes").EnumerateArray().Select(n => n.GetProperty("id").GetString()!).Order().ToArray();

    private static string[] Sorted(params string[] ids) => ids.Order().ToArray();
}
