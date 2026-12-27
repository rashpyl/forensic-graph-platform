using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ForensicGraph.Tests.Integration;

/// <summary>
/// End-to-end checks of suggested associations against the real HTTP pipeline and
/// PostgreSQL. Every test builds its own small case:
/// <code>
///   event 1: Anna (suspect), Petr (perpetrator), Officer (officer)
///   event 2: Petr (suspect), Jan (suspect), Officer (officer), Olga (victim)
/// </code>
/// In the co-offending graph Anna – Petr – Jan; the officer and the victim connect no one.
/// </summary>
public sealed class LinkSuggestionApiTests : IClassFixture<SecurityIntegrationTests.Sessions>
{
    private readonly SecurityIntegrationTests.Sessions _s;

    public LinkSuggestionApiTests(SecurityIntegrationTests.Sessions sessions)
    {
        _s = sessions;
    }

    [SkippableFact]
    public async Task Suggestions_follow_offender_roles_and_explain_the_common_contact()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        var c = await CreateCaseAsync();

        var list = await SuggestionsAsync(c.Anna);

        Assert.Equal(new[] { c.Jan, c.Petr }, list.Select(PersonId));
        var jan = list[0];
        Assert.Equal(1 / Math.Log(2), jan.GetProperty("score").GetDouble(), 3);
        Assert.Equal(1, jan.GetProperty("commonContactCount").GetInt32());
        var contact = Assert.Single(jan.GetProperty("commonContacts").EnumerateArray());
        Assert.Equal(c.Petr, contact.GetProperty("personId").GetGuid());
        Assert.Equal("Petr Suggest", contact.GetProperty("personName").GetString());
        Assert.Equal(1, contact.GetProperty("toPerson").GetProperty("sharedOffenceEvents").GetInt32());
        Assert.Equal(1, contact.GetProperty("toSuggested").GetProperty("sharedOffenceEvents").GetInt32());

        // Offended together but no common contact: suggested with score 0.
        Assert.Equal(0, list[1].GetProperty("score").GetDouble());
        Assert.Equal(1, list[1].GetProperty("sharedOffenceEvents").GetInt32());
        Assert.DoesNotContain(list, s => PersonId(s) == c.Officer || PersonId(s) == c.Olga);
    }

    [SkippableFact]
    public async Task Viewer_reads_suggestions_but_only_editors_dismiss_them_and_dismissals_are_audited()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        var c = await CreateCaseAsync();
        var url = $"/api/persons/{c.Anna}/suggestions/{c.Jan}/dismissal";

        var viewerRead = await _s.Viewer.GetAsync($"/api/persons/{c.Anna}/suggestions");
        var viewerDismiss = await _s.Viewer.PostAsync(url, new { reason = "Not related." });
        var dismissed = await _s.Analyst.PostAsync(url, new { reason = "Different Jan, checked the address." });
        var again = await _s.Analyst.PostAsync($"/api/persons/{c.Jan}/suggestions/{c.Anna}/dismissal", new { });
        var afterDismiss = await SuggestionsAsync(c.Anna);
        var audited = await AuditedTypesAsync(c.Jan);

        Assert.Equal(HttpStatusCode.OK, viewerRead.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, viewerDismiss.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, dismissed.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        Assert.DoesNotContain(afterDismiss, s => PersonId(s) == c.Jan);
        Assert.Single(audited, t => t == "DismissedSuggestion");

        var viewerRestore = await _s.Viewer.DeleteAsync(url);
        var restored = await _s.Analyst.DeleteAsync(url);
        var restoredAgain = await _s.Analyst.DeleteAsync(url);

        Assert.Equal(HttpStatusCode.Forbidden, viewerRestore.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, restored.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, restoredAgain.StatusCode);
        Assert.Contains(await SuggestionsAsync(c.Anna), s => PersonId(s) == c.Jan);
    }

    [SkippableFact]
    public async Task Confirming_creates_an_association_and_the_pair_is_no_longer_suggested()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        var c = await CreateCaseAsync();

        var confirmed = await _s.Analyst.PostAsync($"/api/persons/{c.Anna}/associations",
            new { otherPersonId = c.Jan, type = "accomplice", confidence = 2, note = "Confirmed from a suggestion." });
        var dismissAssociated = await _s.Analyst.PostAsync(
            $"/api/persons/{c.Anna}/suggestions/{c.Jan}/dismissal", new { });

        Assert.Equal(HttpStatusCode.Created, confirmed.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, dismissAssociated.StatusCode);
        Assert.DoesNotContain(await SuggestionsAsync(c.Anna), s => PersonId(s) == c.Jan);
    }

    [SkippableFact]
    public async Task Graph_suggestions_cover_pairs_among_the_given_persons_once()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        var c = await CreateCaseAsync();

        var response = await _s.Viewer.PostAsync("/api/graph/suggestions",
            new { personIds = new[] { c.Anna, c.Jan, c.Olga, c.Officer } });
        var tooMany = await _s.Viewer.PostAsync("/api/graph/suggestions",
            new { personIds = Enumerable.Range(0, 301).Select(_ => Guid.NewGuid()).ToArray() });
        var badLimit = await _s.Viewer.PostAsync("/api/graph/suggestions",
            new { personIds = new[] { c.Anna, c.Jan }, limit = 101 });
        var limited = await _s.Viewer.PostAsync("/api/graph/suggestions",
            new { personIds = new[] { c.Anna, c.Petr, c.Jan }, limit = 1 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var links = (await response.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().ToList();
        var link = Assert.Single(links);
        var (a, b) = c.Anna.CompareTo(c.Jan) < 0 ? (c.Anna, c.Jan) : (c.Jan, c.Anna);
        Assert.Equal(a, link.GetProperty("personAId").GetGuid());
        Assert.Equal(b, PersonId(link.GetProperty("suggestion")));
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badLimit.StatusCode);
        var best = Assert.Single((await limited.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray());
        Assert.Equal(1 / Math.Log(2), best.GetProperty("suggestion").GetProperty("score").GetDouble(), 3);
    }

    [SkippableFact]
    public async Task Deleting_a_person_removes_their_dismissals()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        var c = await CreateCaseAsync();
        (await _s.Analyst.PostAsync($"/api/persons/{c.Anna}/suggestions/{c.Jan}/dismissal", new { }))
            .EnsureSuccessStatusCode();

        var deleted = await _s.Analyst.DeleteAsync($"/api/persons/{c.Anna}");

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Contains("DismissedSuggestion", await AuditedTypesAsync(c.Jan));
    }

    [SkippableFact]
    public async Task Unknown_person_and_invalid_limit_are_rejected()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        var c = await CreateCaseAsync();

        var unknown = await _s.Viewer.GetAsync($"/api/persons/{Guid.NewGuid()}/suggestions");
        var badLimit = await _s.Viewer.GetAsync($"/api/persons/{c.Anna}/suggestions?limit=0");
        var longReason = await _s.Analyst.PostAsync($"/api/persons/{c.Anna}/suggestions/{c.Jan}/dismissal",
            new { reason = new string('x', 501) });

        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badLimit.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, longReason.StatusCode);
    }

    private sealed record Case(Guid Anna, Guid Petr, Guid Jan, Guid Olga, Guid Officer);

    private async Task<Case> CreateCaseAsync()
    {
        var anna = await CreatePersonAsync("Anna");
        var petr = await CreatePersonAsync("Petr");
        var jan = await CreatePersonAsync("Jan");
        var olga = await CreatePersonAsync("Olga");
        var officer = await CreatePersonAsync("Officer");
        var first = await CreateEventAsync("First");
        var second = await CreateEventAsync("Second");

        await AssignAsync(first, anna, "suspect");
        await AssignAsync(first, petr, "perpetrator");
        await AssignAsync(first, officer, "officer");
        await AssignAsync(second, petr, "suspect");
        await AssignAsync(second, jan, "suspect");
        await AssignAsync(second, officer, "officer");
        await AssignAsync(second, olga, "victim");
        return new Case(anna, petr, jan, olga, officer);
    }

    private async Task<Guid> CreateEventAsync(string title)
    {
        var response = await _s.Analyst.PostAsync("/api/events", new
        {
            title,
            eventType = "burglary",
            description = "Created by an integration test.",
            occurredAt = DateTime.UtcNow.AddDays(-1),
            severity = 2,
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private async Task<Guid> CreatePersonAsync(string firstName)
    {
        var response = await _s.Analyst.PostAsync("/api/persons", new { firstName, lastName = "Suggest" });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private async Task AssignAsync(Guid eventId, Guid personId, string role) =>
        (await _s.Analyst.PostAsync($"/api/events/{eventId}/persons", new { personId, role })).EnsureSuccessStatusCode();

    private async Task<List<JsonElement>> SuggestionsAsync(Guid personId)
    {
        var list = await _s.Analyst.Http.GetFromJsonAsync<JsonElement>($"/api/persons/{personId}/suggestions");
        return list.EnumerateArray().ToList();
    }

    private static Guid PersonId(JsonElement suggestion) => suggestion.GetProperty("personId").GetGuid();

    private async Task<List<string>> AuditedTypesAsync(Guid entityId)
    {
        var page = await _s.Admin.Http.GetFromJsonAsync<JsonElement>($"/api/audit?entityId={entityId}&pageSize=200");
        return page.GetProperty("items").EnumerateArray()
            .Select(e => e.GetProperty("entityType").GetString()!)
            .ToList();
    }
}
