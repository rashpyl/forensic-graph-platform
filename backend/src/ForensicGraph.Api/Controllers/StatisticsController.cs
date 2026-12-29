using ForensicGraph.Application.Analysis;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace ForensicGraph.Api.Controllers;

/// <summary>
/// The statistics module (specification §3.4). Read-only and open to every signed-in user:
/// it returns counts, places and person names, which every role sees elsewhere too.
/// </summary>
[ApiController]
[Route("api/statistics")]
[Produces("application/json")]
public sealed class StatisticsController : ControllerBase
{
    private readonly AnalysisService _service;

    public StatisticsController(AnalysisService service)
    {
        _service = service;
    }

    /// <summary>
    /// Totals, events by type, by severity and per month, the places with most events, the
    /// persons with most connections and the connected components of the network. <c>from</c>
    /// and <c>to</c> (UTC, <c>to</c> exclusive) limit the event counts, monthly trend and
    /// hotspots; the network figures are always computed over the whole database.
    /// </summary>
    [HttpGet(Name = "GetStatistics")]
    [ProducesResponseType(typeof(StatisticsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public Task<StatisticsDto> Get([FromQuery] StatisticsQuery query, CancellationToken cancellationToken)
    {
        return _service.GetStatisticsAsync(query, cancellationToken);
    }
}
