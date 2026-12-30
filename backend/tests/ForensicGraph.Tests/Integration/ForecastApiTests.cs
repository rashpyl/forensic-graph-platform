using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ForensicGraph.Domain.CrimeEvents;
using ForensicGraph.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ForensicGraph.Tests.Integration;

/// <summary>
/// Forecasts of the next event of a case against the real HTTP pipeline and PostgreSQL. The
/// batch job of the ML module is simulated by writing a run and forecast rows directly.
/// </summary>
public sealed class ForecastApiTests : IClassFixture<SecurityIntegrationTests.Sessions>
{
    private static readonly DateTime Day = new(1995, 6, 1, 8, 0, 0, DateTimeKind.Utc);

    private readonly SecurityIntegrationTests.Sessions _s;

    public ForecastApiTests(SecurityIntegrationTests.Sessions sessions)
    {
        _s = sessions;
    }

    [SkippableFact]
    public async Task Forecast_is_read_from_any_event_of_the_case_and_compared_with_what_followed()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        // Days 0, 1, 2 were known; day 5 happened after the forecast's moment (day 3).
        var e = await CreateEventsAsync(0, 1, 2, 5, 1);
        await LinkAsync((e[0], e[1]), (e[1], e[2]), (e[2], e[3]));
        await StoreAsync(Day.AddDays(3), (new[] { e[0], e[1], e[2] }, 0.62, Details(e[1])));

        var fromFirst = await GetAsync(e[0]);
        var fromLater = await GetAsync(e[3]);
        var alone = await GetAsync(e[4]);

        var f = fromFirst.GetProperty("forecast");
        Assert.Equal(0.62, f.GetProperty("probability30").GetDouble(), 3);
        Assert.True(f.GetProperty("isLikely").GetBoolean());
        Assert.False(f.GetProperty("isStale").GetBoolean());
        Assert.Equal("harassment", f.GetProperty("types")[0].GetProperty("type").GetString());
        Assert.Equal(24, f.GetProperty("hours").GetArrayLength());
        Assert.Equal("Street 1", f.GetProperty("places")[0].GetProperty("address").GetString());
        Assert.Equal(e[3], f.GetProperty("followedBy").GetProperty("id").GetGuid());
        Assert.Equal(e[0], fromLater.GetProperty("forecast").GetProperty("caseEventIds")[0].GetGuid());
        Assert.False(alone.TryGetProperty("forecast", out var none) && none.ValueKind != JsonValueKind.Null);

        // A link recorded since brings another early event into the case.
        await LinkAsync((e[4], e[0]));
        Assert.True((await GetAsync(e[0])).GetProperty("forecast").GetProperty("isStale").GetBoolean());
    }

    [SkippableFact]
    public async Task Graph_gets_only_likely_forecasts_of_its_cases_most_likely_first()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        var e = await CreateEventsAsync(0, 1, 0, 1, 0, 1, 0, 1);
        await LinkAsync((e[0], e[1]), (e[2], e[3]), (e[4], e[5]), (e[6], e[7]));
        await StoreAsync(Day.AddDays(3),
            (new[] { e[0], e[1] }, 0.3, """{"hours":"oops"}"""),
            (new[] { e[2], e[3] }, 0.8, Details(e[2])),
            (new[] { e[4], e[5] }, 0.05, Details(e[4])),
            (new[] { e[6], e[7] }, 0.9, Details(e[6])));

        var response = await _s.Viewer.PostAsync("/api/graph/forecasts", new { eventIds = new[] { e[1], e[2], e[3], e[4] } });
        var tooMany = await _s.Viewer.PostAsync("/api/graph/forecasts",
            new { eventIds = Enumerable.Range(0, 301).Select(_ => Guid.NewGuid()).ToArray() });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var list = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("forecasts").EnumerateArray().ToList();
        Assert.Equal(new[] { 0.8, 0.3 }, list.Select(f => Math.Round(f.GetProperty("probability30").GetDouble(), 3)));
        // Details of an unexpected shape: the probability is still shown.
        Assert.Empty(list[1].GetProperty("hours").EnumerateArray());
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
    }

    [SkippableFact]
    public async Task Unknown_event_is_404()
    {
        Skip.IfNot(SecurityApiFactory.IsConfigured, "FG_TEST_POSTGRES not set");
        Assert.Equal(HttpStatusCode.NotFound, (await _s.Viewer.GetAsync($"/api/events/{Guid.NewGuid()}/forecast")).StatusCode);
    }

    private static string Details(Guid place) => JsonSerializer.Serialize(new
    {
        types = new[] { new { type = 13, probability = 0.97 } },
        hours = Enumerable.Repeat(1.0 / 24, 24),
        weekdays = Enumerable.Repeat(1.0 / 7, 7),
        places = new[] { new { eventId = place, visits = 2, share = 0.7 } },
        radiusKm = 0.6,
        factors = new[] { new { factor = "number of events", effect = 1.2, text = "3 events" } },
    });

    private async Task<JsonElement> GetAsync(Guid eventId) =>
        await _s.Viewer.Http.GetFromJsonAsync<JsonElement>($"/api/events/{eventId}/forecast");

    private async Task<Guid[]> CreateEventsAsync(params int[] days)
    {
        var ids = new Guid[days.Length];
        for (var i = 0; i < days.Length; i++)
        {
            var response = await _s.Analyst.PostAsync("/api/events", new
            {
                title = $"Event {i}",
                eventType = "harassment",
                description = "Created by an integration test.",
                occurredAt = Day.AddDays(days[i]),
                severity = 2,
                latitude = 47.0 + i * 0.01,
                longitude = 12.0,
                address = $"Street {i}",
            });
            response.EnsureSuccessStatusCode();
            ids[i] = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        }

        return ids;
    }

    private async Task LinkAsync(params (Guid From, Guid To)[] links)
    {
        foreach (var (from, to) in links)
        {
            (await _s.Analyst.PostAsync($"/api/events/{from}/links", new { toEventId = to, note = "Same caller." }))
                .EnsureSuccessStatusCode();
        }
    }

    /// <summary>What the batch job does: one run and its forecasts.</summary>
    private async Task StoreAsync(DateTime asOf, params (Guid[] Events, double P30, string Details)[] rows)
    {
        using var scope = _s.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ForensicGraphDbContext>();
        var run = ForecastRun.Create(DateTime.UtcNow, asOf, "Europe/Prague", "test-forecast", 1000, 100, 50, rows.Length);
        db.ForecastRuns.Add(run);
        await db.SaveChangesAsync();
        db.CaseForecasts.AddRange(rows.Select(r => CaseForecast.Create(r.Events, asOf.AddDays(-1), r.P30 / 2, r.P30, r.Details, run.Id)));
        await db.SaveChangesAsync();
    }
}
