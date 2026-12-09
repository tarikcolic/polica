using Market.Application.Modules.Dispensing.Commands.Create;
using Market.Application.Modules.Dispensing.Queries.DispensableMedications;
using Market.Application.Modules.Dispensing.Queries.GetById;
using Market.Application.Modules.Dispensing.Queries.List;
using Market.Application.Modules.Dispensing.Queries.Preview;
using Market.Shared.Constants;
using Market.Shared.Dtos;

namespace Market.API.Controllers;

/// <summary>
/// Polica (#15): dispensing by FEFO (izdavanje): the autocomplete of available medications, the allocation preview,
/// creating a dispense, and the history with its detail.
/// </summary>
/// <remarks>
/// No logic here: every action builds a command or query and sends it through MediatR (ISender), which runs the
/// validator and then the handler in the Application layer.
/// Authorization (issue #15: "pharmacist or manager of the pharmacy"):
/// <list type="bullet">
/// <item>Available medications, preview, create: "PharmacyStaff" (manager or pharmacist). The handlers use the user's
/// OWN pharmacy (read from the database), so nobody can dispense from another pharmacy's stock. The administrator has
/// no pharmacy and does not dispense.</item>
/// <item>History and detail: any logged-in user; a manager or pharmacist sees only their own pharmacy, the administrator
/// the whole chain with a pharmacy filter (checked in the handlers, like the stock overview of #14).</item>
/// </list>
/// There is no PUT and no DELETE: a dispense is a fact (the packs are with the patient). A mistake would be corrected by
/// a new document, never by changing history.
/// </remarks>
[ApiController]
[Route("api/dispenses")]
public sealed class DispensesController(ISender sender) : ControllerBase
{
    /// <summary>
    /// One page of the dispense history, newest first; optional filters: dispensedFrom, dispensedTo ("yyyy-MM-dd",
    /// inclusive, Sarajevo days), type (1 Prescription, 2 OverTheCounter), pharmacyId (administrator).
    /// </summary>
    [HttpGet]
    [Authorize] // every role; the handler limits a manager or pharmacist to their own pharmacy
    [ProducesResponseType(typeof(PageResult<ListDispensesQueryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<PageResult<ListDispensesQueryDto>> List([FromQuery] ListDispensesQuery query, CancellationToken ct)
    {
        return await sender.Send(query, ct);
    }

    /// <summary>
    /// Autocomplete of a dispense line: up to "limit" (default 10, max 50) active medications whose name contains "q"
    /// or whose ATC code starts with it, that have usable (not expired, not recalled) packs in the user's pharmacy, with
    /// that quantity.
    /// </summary>
    /// <remarks>
    /// A literal segment ("medications"), so it never collides with "{id:int}" below; the int constraint would not match
    /// it anyway.
    /// </remarks>
    [HttpGet("medications")]
    [Authorize(Policy = PolicyNames.PharmacyStaff)]
    [ProducesResponseType(typeof(List<DispensableMedicationDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<List<DispensableMedicationDto>> SearchMedications(
        [FromQuery] SearchDispensableMedicationsQuery query, CancellationToken ct)
    {
        return await sender.Send(query, ct);
    }

    /// <summary>
    /// One dispense with its rows (lots used); 404 if it does not exist, 403 for another pharmacy's dispense.
    /// </summary>
    [HttpGet("{id:int}")]
    [Authorize] // every role; 403 for another pharmacy's dispense (handler)
    [ProducesResponseType(typeof(GetDispenseByIdQueryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    public async Task<GetDispenseByIdQueryDto> GetById(int id, CancellationToken ct)
    {
        return await sender.Send(new GetDispenseByIdQuery { Id = id }, ct);
    }

    /// <summary>
    /// Allocation preview: which lots FEFO would use for these lines, and whether each line is covered. Nothing is
    /// saved. 400 for invalid lines or an unknown / deactivated medication.
    /// </summary>
    /// <remarks>POST because the lines are a JSON body; it is still a read-only query (no state changes).</remarks>
    [HttpPost("preview")]
    [Authorize(Policy = PolicyNames.PharmacyStaff)]
    [ProducesResponseType(typeof(PreviewDispenseQueryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<PreviewDispenseQueryDto> Preview([FromBody] PreviewDispenseQuery query, CancellationToken ct)
    {
        return await sender.Send(query, ct);
    }

    /// <summary>
    /// Dispenses from the user's own pharmacy by FEFO. 201 with { id } and a Location header to GET {id}.
    /// 400 with field errors per line (prescription rules, unknown or deactivated medication, not enough usable stock):
    /// nothing is saved unless every line is covered. 409 when another user changed the same stock at the same moment.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = PolicyNames.PharmacyStaff)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> Create([FromBody] CreateDispenseCommand command, CancellationToken ct)
    {
        var id = await sender.Send(command, ct);
        return CreatedAtAction(nameof(GetById), new { id }, new { id });
    }
}
