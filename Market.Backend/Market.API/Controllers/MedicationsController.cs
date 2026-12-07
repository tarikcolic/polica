using Market.Application.Modules.Medications.Commands.Create;
using Market.Application.Modules.Medications.Commands.SetActive;
using Market.Application.Modules.Medications.Commands.Update;
using Market.Application.Modules.Medications.Queries.GetById;
using Market.Application.Modules.Medications.Queries.List;
using Market.Application.Modules.Medications.Queries.Search;
using Market.Shared.Constants;
using Market.Shared.Dtos;

namespace Market.API.Controllers;

/// <summary>
/// Polica (#10): the medication catalog of the chain.
/// </summary>
/// <remarks>
/// No logic here: every action builds a command or query and sends it through MediatR (ISender), which runs the
/// validator and then the handler in the Application layer.
/// Authorization (issue #10: "administrator writes; all roles read"):
/// <list type="bullet">
/// <item>List, search (autocomplete), get by id: any logged-in user (no attribute: the fallback policy in
/// Market.API/DependencyInjection.cs requires an authenticated user everywhere).</item>
/// <item>Create, update, activate, deactivate: "Admin" policy, checked again in the handlers.</item>
/// </list>
/// There is no DELETE: a medication is deactivated, so the batches, orders and dispenses that point to it (#12-#20)
/// stay readable.
/// </remarks>
[ApiController]
[Route("api/medications")]
public sealed class MedicationsController(ISender sender) : ControllerBase
{
    /// <summary>
    /// One page of the catalog. Optional: search (name contains or ATC starts with), dosageFormId, manufacturerId,
    /// prescriptionOnly, isActive, sortBy (Name | AtcCode), sortDescending.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(PageResult<ListMedicationsQueryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    public async Task<PageResult<ListMedicationsQueryDto>> List([FromQuery] ListMedicationsQuery query, CancellationToken ct)
    {
        return await sender.Send(query, ct);
    }

    /// <summary>
    /// Autocomplete: up to "limit" (default 10, max 50) ACTIVE medications whose name contains "q" or whose ATC code
    /// starts with it, as (id, name, strength, atcCode). 400 when q is empty.
    /// </summary>
    [HttpGet("search")]
    [ProducesResponseType(typeof(List<MedicationSearchResultDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    public async Task<List<MedicationSearchResultDto>> Search([FromQuery] SearchMedicationsQuery query, CancellationToken ct)
    {
        return await sender.Send(query, ct);
    }

    /// <summary>
    /// One medication; 404 if it does not exist.
    /// </summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(GetMedicationByIdQueryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    public async Task<GetMedicationByIdQueryDto> GetById(int id, CancellationToken ct)
    {
        return await sender.Send(new GetMedicationByIdQuery { Id = id }, ct);
    }

    /// <summary>
    /// Adds a medication (administrator), always active. 201 with { id } and a Location header to GET {id}.
    /// An invalid ATC code, an unknown manufacturer/dosage form or a duplicate returns 400 with field errors.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = PolicyNames.Admin)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult> Create([FromBody] CreateMedicationCommand command, CancellationToken ct)
    {
        var id = await sender.Send(command, ct);
        return CreatedAtAction(nameof(GetById), new { id }, new { id });
    }

    /// <summary>
    /// Updates a medication (administrator). 204 on success. Does not change IsActive.
    /// </summary>
    [HttpPut("{id:int}")]
    [Authorize(Policy = PolicyNames.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    public async Task Update(int id, [FromBody] UpdateMedicationCommand command, CancellationToken ct)
    {
        // The Id comes from the route; the body cannot set it ([JsonIgnore] on the command).
        command.Id = id;
        await sender.Send(command, ct);
        // no return value → 204 No Content (EmptyResultToNoContentFilter)
    }

    /// <summary>
    /// Activates a medication (administrator). 204 on success, also when it was already active.
    /// </summary>
    [HttpPost("{id:int}/activate")]
    [Authorize(Policy = PolicyNames.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    public async Task Activate(int id, CancellationToken ct)
    {
        await sender.Send(new SetMedicationActiveCommand { Id = id, IsActive = true }, ct);
    }

    /// <summary>
    /// Deactivates a medication (administrator): it is no longer offered by the autocomplete search. 204 on success.
    /// </summary>
    [HttpPost("{id:int}/deactivate")]
    [Authorize(Policy = PolicyNames.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    public async Task Deactivate(int id, CancellationToken ct)
    {
        await sender.Send(new SetMedicationActiveCommand { Id = id, IsActive = false }, ct);
    }
}
