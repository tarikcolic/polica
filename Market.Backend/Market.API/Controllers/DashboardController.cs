using Market.Application.Modules.Dashboard.Queries.Chain;
using Market.Application.Modules.Dashboard.Queries.Pharmacy;
using Market.Shared.Constants;

namespace Market.API.Controllers;

/// <summary>
/// Polica (#21): the two dashboards (step 8 of the main flow, #3): the chain administrator's and the pharmacy manager's.
/// </summary>
/// <remarks>
/// One GET per dashboard, each returning one DTO with everything the page shows (issue #21). No logic here: MediatR runs
/// the handler in the Application layer. A pharmacist has no dashboard (403 on both); the start page shows them the
/// welcome card instead.
/// </remarks>
[ApiController]
[Route("api/dashboard")]
public sealed class DashboardController(ISender sender) : ControllerBase
{
    /// <summary>The chain dashboard: cards, loss per month (12 months), stock value and loss per pharmacy.</summary>
    [HttpGet("chain")]
    [Authorize(Policy = PolicyNames.Admin)]
    [ProducesResponseType(typeof(GetChainDashboardQueryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<GetChainDashboardQueryDto> Chain(CancellationToken ct)
    {
        return await sender.Send(new GetChainDashboardQuery(), ct);
    }

    /// <summary>The manager's dashboard of their own pharmacy: cards, to-do counts, medications below the minimum.</summary>
    [HttpGet("pharmacy")]
    [Authorize(Policy = PolicyNames.Manager)]
    [ProducesResponseType(typeof(GetPharmacyDashboardQueryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<GetPharmacyDashboardQueryDto> Pharmacy(CancellationToken ct)
    {
        return await sender.Send(new GetPharmacyDashboardQuery(), ct);
    }
}
