using Market.Application.Modules.ExpiryAlerts.Commands.Acknowledge;
using Market.Application.Modules.ExpiryAlerts.Commands.Raise;
using Market.Application.Modules.ExpiryAlerts.Queries.List;
using Market.Application.Modules.ExpiryAlerts.Queries.UnacknowledgedCount;
using Market.Shared.Constants;
using Market.Shared.Dtos;

namespace Market.API.Controllers;

/// <summary>
/// Polica (#16): expiry alerts: the list, the header badge count, acknowledging, and running the job on demand.
/// </summary>
/// <remarks>
/// No logic here: every action builds a command or query and sends it through MediatR (ISender), which runs the
/// validator and then the handler in the Application layer. The alerts themselves are raised by the background job
/// (ExpiryAlertJob, Infrastructure), which sends the same RaiseExpiryAlertsCommand as the "run" action below.
/// Authorization (issue #16):
/// <list type="bullet">
/// <item>List and count: any logged-in user; the handlers limit a manager or pharmacist to their own pharmacy, the
/// administrator sees the whole chain (list: with a pharmacy filter).</item>
/// <item>Acknowledge: "PharmacyStaff" (pharmacist or manager); the handler checks that the alert is their pharmacy's.</item>
/// <item>Run: "Admin" ("administrator endpoint to run it on demand (demo and testing)").</item>
/// </list>
/// </remarks>
[ApiController]
[Route("api/expiry-alerts")]
public sealed class ExpiryAlertsController(ISender sender) : ControllerBase
{
    /// <summary>
    /// One page of alerts, earliest expiry first; optional filters: level (1 First, 2 Second, 3 Expired), acknowledged
    /// (true/false), search (medication name, ATC prefix, lot prefix), includeResolved (default false), pharmacyId
    /// (administrator).
    /// </summary>
    [HttpGet]
    [Authorize] // every role; scoped in the handler
    [ProducesResponseType(typeof(PageResult<ListExpiryAlertsQueryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<PageResult<ListExpiryAlertsQueryDto>> List(
        [FromQuery] ListExpiryAlertsQuery query, CancellationToken ct)
    {
        return await sender.Send(query, ct);
    }

    /// <summary>
    /// { count }: alerts that are not acknowledged and whose batch is still on the shelf (the header badge). The same
    /// number as the list with acknowledged=false and resolved hidden.
    /// </summary>
    [HttpGet("unacknowledged-count")]
    [Authorize] // every role; scoped in the handler
    [ProducesResponseType(typeof(UnacknowledgedAlertCountDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<UnacknowledgedAlertCountDto> UnacknowledgedCount(CancellationToken ct)
    {
        return await sender.Send(new GetUnacknowledgedAlertCountQuery(), ct);
    }

    /// <summary>
    /// Acknowledges an alert of the user's own pharmacy. 204 on success; 403 for the administrator or another pharmacy's
    /// alert; 404 when it does not exist; 409 when it was already acknowledged.
    /// </summary>
    [HttpPost("{id:int}/acknowledge")]
    [Authorize(Policy = PolicyNames.PharmacyStaff)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status409Conflict)]
    public async Task Acknowledge(int id, CancellationToken ct)
    {
        await sender.Send(new AcknowledgeExpiryAlertCommand { Id = id }, ct);
        // no return value → 204 No Content (EmptyResultToNoContentFilter)
    }

    /// <summary>
    /// Runs the expiry alert job now, for the whole chain, and returns what it did. Safe to call any number of times: it
    /// only raises alerts that do not exist yet.
    /// </summary>
    [HttpPost("run")]
    [Authorize(Policy = PolicyNames.Admin)]
    [ProducesResponseType(typeof(RaiseExpiryAlertsResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<RaiseExpiryAlertsResultDto> Run(CancellationToken ct)
    {
        return await sender.Send(new RaiseExpiryAlertsCommand(), ct);
    }
}
