using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ForensicGraph.Tests.Integration;

/// <summary>
/// End-to-end checks of <c>/api/persons/{id}/associations</c> against the real HTTP
/// pipeline and PostgreSQL: the undirected pair, conflicts, role checks, the audit
/// log and cleanup when a person is deleted.
/// </summary>
public sealed class PersonAssociationApiTests : IClassFixture<SecurityIntegrationTests.Sessions>
{
    private readonly SecurityIntegrationTests.Sessions _s;

    public PersonAssociationApiTests(SecurityIntegrationTests.Sessions sessions)
    {
        _s = sessions;
    }

    [SkippableFact]
    public async Task Association_round_trip_with_conflicts()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        var anna = await CreatePersonAsync("Anna");
        var petr = await CreatePersonAsync("Petr");

        var created = await _s.Analyst.PostAsync($"/api/persons/{anna}/associations", Body(petr));
        var reversed = await _s.Analyst.PostAsync($"/api/persons/{petr}/associations", Body(anna));
        var self = await _s.Analyst.PostAsync($"/api/persons/{anna}/associations", Body(anna));
        var createdBody = await created.Content.ReadFromJsonAsync<JsonElement>();
        var version = createdBody.GetProperty("version").GetUInt32();

        var updated = await _s.Analyst.PutAsync($"/api/persons/{petr}/associations/{anna}",
            new { type = "family", confidence = 5, note = "Brother", version });
        var stale = await _s.Analyst.PutAsync($"/api/persons/{anna}/associations/{petr}",
            new { type = "friend", confidence = 1, version });
        var forPetr = await ListAsync(petr);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("Petr Test", createdBody.GetProperty("otherPersonName").GetString());
        Assert.Equal(HttpStatusCode.Conflict, reversed.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, self.StatusCode);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var only = Assert.Single(forPetr);
        Assert.Equal(anna, only.GetProperty("otherPersonId").GetGuid());
        Assert.Equal("family", only.GetProperty("type").GetString());

        var deleted = await _s.Analyst.DeleteAsync($"/api/persons/{petr}/associations/{anna}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Empty(await ListAsync(anna));
    }

    [SkippableFact]
    public async Task Viewer_can_read_associations_but_not_change_them()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        var anna = await CreatePersonAsync("Anna");
        var petr = await CreatePersonAsync("Petr");
        var jan = await CreatePersonAsync("Jan");
        (await _s.Analyst.PostAsync($"/api/persons/{anna}/associations", Body(petr))).EnsureSuccessStatusCode();

        var read = await _s.Viewer.GetAsync($"/api/persons/{anna}/associations");
        var create = await _s.Viewer.PostAsync($"/api/persons/{anna}/associations", Body(jan));
        var update = await _s.Viewer.PutAsync($"/api/persons/{anna}/associations/{petr}", new { type = "friend", confidence = 1 });
        var delete = await _s.Viewer.DeleteAsync($"/api/persons/{anna}/associations/{petr}");

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, update.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
    }

    [SkippableFact]
    public async Task Audit_entry_is_found_by_either_person()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        var anna = await CreatePersonAsync("Anna");
        var petr = await CreatePersonAsync("Petr");
        (await _s.Analyst.PostAsync($"/api/persons/{anna}/associations", Body(petr))).EnsureSuccessStatusCode();

        Assert.Contains("PersonAssociation", await AuditedTypesAsync(anna));
        Assert.Contains("PersonAssociation", await AuditedTypesAsync(petr));
    }

    [SkippableFact]
    public async Task Deleting_a_person_removes_their_associations()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        var anna = await CreatePersonAsync("Anna");
        var petr = await CreatePersonAsync("Petr");
        (await _s.Analyst.PostAsync($"/api/persons/{anna}/associations", Body(petr))).EnsureSuccessStatusCode();

        (await _s.Analyst.DeleteAsync($"/api/persons/{anna}")).EnsureSuccessStatusCode();

        Assert.Empty(await ListAsync(petr));
    }

    [SkippableFact]
    public async Task Parallel_creates_of_one_pair_never_fail_with_500()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        var anna = await CreatePersonAsync("Anna");
        var petr = await CreatePersonAsync("Petr");

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(i => i % 2 == 0
            ? _s.Analyst.PostAsync($"/api/persons/{anna}/associations", Body(petr))
            : _s.Analyst.PostAsync($"/api/persons/{petr}/associations", Body(anna))));
        var statuses = responses.Select(r => r.StatusCode).ToList();

        Assert.Equal(1, statuses.Count(s => s == HttpStatusCode.Created));
        Assert.All(statuses, s => Assert.Contains(s, new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }));
    }

    private static object Body(Guid otherPersonId) =>
        new { otherPersonId, type = "accomplice", confidence = 3, note = "Seen together." };

    private async Task<Guid> CreatePersonAsync(string firstName)
    {
        var response = await _s.Analyst.PostAsync("/api/persons", new { firstName, lastName = "Test" });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private async Task<List<JsonElement>> ListAsync(Guid personId)
    {
        var list = await _s.Analyst.Http.GetFromJsonAsync<JsonElement>($"/api/persons/{personId}/associations");
        return list.EnumerateArray().ToList();
    }

    private async Task<List<string>> AuditedTypesAsync(Guid entityId)
    {
        var page = await _s.Admin.Http.GetFromJsonAsync<JsonElement>($"/api/audit?entityId={entityId}&pageSize=200");
        return page.GetProperty("items").EnumerateArray()
            .Select(e => e.GetProperty("entityType").GetString()!)
            .ToList();
    }
}
