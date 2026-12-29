using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ForensicGraph.Domain.CrimeEvents;
using ForensicGraph.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ForensicGraph.Tests.Integration;

/// <summary>
/// Suggested links between events against the real HTTP pipeline and PostgreSQL. The batch
/// job of the ML module is simulated by writing a model run and suggestion rows directly.
/// </summary>
public sealed class EventSuggestionApiTests : IClassFixture<SecurityIntegrationTests.Sessions>
{
    private const string Explanation =
        """{"factors":[{"factor":"time apart","effect":3.1,"text":"9 minutes apart"},{"factor":"distance","effect":2.0,"text":"1.2 km apart"}],"sharedWords":["kia","sportage"]}""";

    private readonly SecurityIntegrationTests.Sessions _s;

    public EventSuggestionApiTests(SecurityIntegrationTests.Sessions sessions)
    {
        _s = sessions;
    }

    [SkippableFact]
    public async Task Shows_the_best_suggestions_above_the_threshold_with_their_reasons()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        var e = await CreateEventsAsync(8);
        await StoreAsync(
            (e[0], e[1], 0.95, Explanation), (e[0], e[2], 0.80, Explanation), (e[3], e[0], 0.70, Explanation),
            (e[0], e[4], 0.60, Explanation), (e[0], e[5], 0.50, Explanation), (e[0], e[6], 0.40, """{"factors":"oops"}"""),
            (e[0], e[7], 0.25, Explanation));

        var viewer = await _s.Viewer.Http.GetFromJsonAsync<JsonElement>($"/api/events/{e[0]}/suggestions");
        var list = viewer.GetProperty("suggestions").EnumerateArray().ToList();

        Assert.Equal(new[] { e[1], e[2], e[3], e[4], e[5] }, list.Select(s => s.GetProperty("eventId").GetGuid()));
        var best = list[0];
        Assert.Equal(0.95, best.GetProperty("probability").GetDouble(), 3);
        Assert.Equal("Event 1", best.GetProperty("title").GetString());
        Assert.Equal("9 minutes apart", best.GetProperty("factors")[0].GetProperty("text").GetString());
        Assert.Equal(new[] { "kia", "sportage" }, best.GetProperty("sharedWords").EnumerateArray().Select(w => w.GetString()));
        Assert.Equal("test-model", viewer.GetProperty("run").GetProperty("modelVersion").GetString());

        // Seen from the other side; a row with an unexpected explanation still shows, without reasons.
        var other = await _s.Viewer.Http.GetFromJsonAsync<JsonElement>($"/api/events/{e[6]}/suggestions");
        var bad = Assert.Single(other.GetProperty("suggestions").EnumerateArray());
        Assert.Equal(e[0], bad.GetProperty("eventId").GetGuid());
        Assert.Empty(bad.GetProperty("factors").EnumerateArray());
    }

    [SkippableFact]
    public async Task Linked_and_dismissed_pairs_are_left_out_and_only_editors_dismiss()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        var e = await CreateEventsAsync(4);
        await StoreAsync((e[0], e[1], 0.9, Explanation), (e[0], e[2], 0.8, Explanation), (e[0], e[3], 0.7, Explanation));
        var url = $"/api/events/{e[0]}/suggestions/{e[2]}/dismissal";

        var linked = await _s.Analyst.PostAsync($"/api/events/{e[1]}/links", new { toEventId = e[0], note = "Confirmed from a suggestion." });
        var viewerDismiss = await _s.Viewer.PostAsync(url, new { reason = "No." });
        var dismissed = await _s.Analyst.PostAsync(url, new { reason = "Different car, checked the plate." });
        var again = await _s.Analyst.PostAsync($"/api/events/{e[2]}/suggestions/{e[0]}/dismissal", new { });
        var dismissLinked = await _s.Analyst.PostAsync($"/api/events/{e[0]}/suggestions/{e[1]}/dismissal", new { });

        Assert.Equal(HttpStatusCode.NoContent, linked.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, viewerDismiss.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, dismissed.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, dismissLinked.StatusCode);
        Assert.Equal(new[] { e[3] }, await SuggestedAsync(e[0]));
        Assert.Contains("DismissedEventSuggestion", await AuditedTypesAsync(e[2]));

        Assert.Equal(HttpStatusCode.Forbidden, (await _s.Viewer.DeleteAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _s.Analyst.DeleteAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _s.Analyst.DeleteAsync(url)).StatusCode);
        Assert.Equal(new[] { e[2], e[3] }, await SuggestedAsync(e[0]));
    }

    [SkippableFact]
    public async Task Graph_gets_the_best_pairs_among_the_given_events()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        var e = await CreateEventsAsync(4);
        await StoreAsync((e[0], e[1], 0.9, Explanation), (e[1], e[2], 0.6, Explanation), (e[2], e[3], 0.95, Explanation));

        var response = await _s.Viewer.PostAsync("/api/graph/event-suggestions", new { eventIds = new[] { e[0], e[1], e[2] }, limit = 1 });
        var tooMany = await _s.Viewer.PostAsync("/api/graph/event-suggestions",
            new { eventIds = Enumerable.Range(0, 301).Select(_ => Guid.NewGuid()).ToArray() });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var link = Assert.Single((await response.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray());
        Assert.Equal(0.9, link.GetProperty("probability").GetDouble(), 3);
        Assert.Equal(
            new[] { e[0], e[1] }.Order(Comparer<Guid>.Create((x, y) => string.CompareOrdinal(x.ToString(), y.ToString()))),
            new[] { link.GetProperty("eventAId").GetGuid(), link.GetProperty("eventBId").GetGuid() });
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
    }

    [SkippableFact]
    public async Task Deleting_an_event_removes_its_suggestions_and_dismissals()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        var e = await CreateEventsAsync(3);
        await StoreAsync((e[0], e[1], 0.9, Explanation), (e[1], e[2], 0.8, Explanation));
        (await _s.Analyst.PostAsync($"/api/events/{e[1]}/suggestions/{e[2]}/dismissal", new { })).EnsureSuccessStatusCode();

        var deleted = await _s.Analyst.DeleteAsync($"/api/events/{e[1]}");
        var unknown = await _s.Viewer.GetAsync($"/api/events/{Guid.NewGuid()}/suggestions");

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Empty(await SuggestedAsync(e[0]));
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        using var scope = _s.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ForensicGraphDbContext>();
        Assert.DoesNotContain(db.EventLinkSuggestions, s => s.EventAId == e[1] || s.EventBId == e[1]);
        Assert.DoesNotContain(db.DismissedEventSuggestions, d => d.EventAId == e[1] || d.EventBId == e[1]);
    }

    private async Task<Guid[]> CreateEventsAsync(int count)
    {
        var ids = new Guid[count];
        for (var i = 0; i < count; i++)
        {
            var response = await _s.Analyst.PostAsync("/api/events", new
            {
                title = $"Event {i}",
                eventType = "trafficOffense",
                description = "Created by an integration test.",
                occurredAt = DateTime.UtcNow.AddDays(-1 - i),
                severity = 1,
            });
            response.EnsureSuccessStatusCode();
            ids[i] = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        }

        return ids;
    }

    /// <summary>What the batch job does: one model run and its suggestion rows.</summary>
    private async Task StoreAsync(params (Guid A, Guid B, double P, string Explanation)[] rows)
    {
        using var scope = _s.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ForensicGraphDbContext>();
        var run = EventLinkModelRun.Create(DateTime.UtcNow, "test-model", 10, 100, 500, rows.Length);
        db.EventLinkModelRuns.Add(run);
        await db.SaveChangesAsync();
        db.EventLinkSuggestions.AddRange(rows.Select(r => EventLinkSuggestion.Create(r.A, r.B, r.P, r.Explanation, run.Id)));
        await db.SaveChangesAsync();
    }

    private async Task<List<Guid>> SuggestedAsync(Guid eventId)
    {
        var body = await _s.Analyst.Http.GetFromJsonAsync<JsonElement>($"/api/events/{eventId}/suggestions");
        return body.GetProperty("suggestions").EnumerateArray().Select(s => s.GetProperty("eventId").GetGuid()).ToList();
    }

    private async Task<List<string>> AuditedTypesAsync(Guid entityId)
    {
        var page = await _s.Admin.Http.GetFromJsonAsync<JsonElement>($"/api/audit?entityId={entityId}&pageSize=200");
        return page.GetProperty("items").EnumerateArray().Select(e => e.GetProperty("entityType").GetString()!).ToList();
    }
}
