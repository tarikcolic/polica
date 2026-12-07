using Market.Application.Modules.Settings.Commands.Update;
using Market.Application.Modules.Settings.Common;
using Market.Application.Modules.Settings.Queries.Get;
using Market.Shared.Constants;
using Market.Shared.Dtos;

namespace Market.API.Controllers;

/// <summary>
/// Polica (#11): the business settings of the chain (expiry alert thresholds, minimum shelf life on receipt,
/// transfer suggestion period).
/// </summary>
/// <remarks>
/// No logic here: each action sends a query or command through MediatR (ISender).
/// <list type="bullet">
/// <item>GET: any logged-in user (no attribute: the fallback policy requires an authenticated user), because later
/// forms of other roles need a value for their own validation.</item>
/// <item>PUT: "Admin" policy (403 for a manager or pharmacist), checked again in the handler.</item>
/// </list>
/// </remarks>
[ApiController]
[Route("api/settings")]
public sealed class SettingsController(ISender sender) : ControllerBase
{
    /// <summary>
    /// The current settings (the single AppSettings row).
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(AppSettingsDto), StatusCodes.Status200OK)]
    public async Task<AppSettingsDto> Get(CancellationToken ct)
    {
        return await sender.Send(new GetAppSettingsQuery(), ct);
    }

    /// <summary>
    /// Saves all four settings (administrator). 204 on success; 400 with field errors when a value is out of range or
    /// the second threshold is not below the first.
    /// </summary>
    [HttpPut]
    [Authorize(Policy = PolicyNames.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task Update([FromBody] UpdateAppSettingsCommand command, CancellationToken ct)
    {
        await sender.Send(command, ct);
        // no return value → 204 No Content (EmptyResultToNoContentFilter)
    }
}
