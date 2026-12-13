using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ForensicGraph.Tests.Integration;

/// <summary>
/// End-to-end checks of creating and editing events through <c>/api/events</c>.
/// </summary>
public sealed class CrimeEventApiTests : IClassFixture<SecurityIntegrationTests.Sessions>
{
    private readonly SecurityIntegrationTests.Sessions _s;

    public CrimeEventApiTests(SecurityIntegrationTests.Sessions sessions)
    {
        _s = sessions;
    }

    [SkippableFact]
    public async Task Creating_an_event_without_description_returns_400()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");

        var response = await _s.Analyst.PostAsync("/api/events", new
        {
            title = "No description",
            eventType = "theft",
            occurredAt = DateTime.UtcNow.AddDays(-1),
            severity = 2,
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("Description must be provided.", body.GetRawText());
    }
}
