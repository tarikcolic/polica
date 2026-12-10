using Market.Application.Modules.Suppliers.Commands.Create;
using Market.Application.Modules.Suppliers.Commands.SetActive;
using Market.Application.Modules.Suppliers.Commands.Update;
using Market.Application.Modules.Suppliers.Queries.GetById;
using Market.Application.Modules.Suppliers.Queries.List;
using Market.Application.Modules.Suppliers.Queries.Lookup;
using Market.Application.Modules.Suppliers.Queries.TaxNumberAvailability;
using Market.Shared.Constants;
using Market.Shared.Dtos;

namespace Market.API.Controllers;

/// <summary>
/// Polica (#9): the suppliers the chain orders medications from.
/// </summary>
/// <remarks>
/// No logic here: every action builds a command or query and sends it through MediatR (ISender), which runs the
/// validator and then the handler in the Application layer.
/// Authorization (issue #9: "administrator writes; manager reads"):
/// <list type="bullet">
/// <item>List and get by id: "AdminOrManager" policy. A manager reads suppliers to order from them (#12);
/// a pharmacist gets 403.</item>
/// <item>Lookup (id, name, JIB): every logged-in role (#23). The pharmacist opens the purchase order list to receive
/// goods (#13), and its supplier filter needs these options; the names are already visible in the order rows.</item>
/// <item>Create, update, activate, deactivate and the JIB availability check: "Admin" policy.</item>
/// </list>
/// The handlers check the role again (defense in depth). There is no DELETE: a supplier is deactivated, so its
/// purchase orders keep pointing to an existing row.
/// </remarks>
[ApiController]
[Route("api/suppliers")]
public sealed class SuppliersController(ISender sender) : ControllerBase
{
    /// <summary>
    /// One page of suppliers, sorted by name; optional filters: search (name or JIB), cityId, isActive.
    /// </summary>
    [HttpGet]
    [Authorize(Policy = PolicyNames.AdminOrManager)]
    [ProducesResponseType(typeof(PageResult<ListSuppliersQueryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<PageResult<ListSuppliersQueryDto>> List([FromQuery] ListSuppliersQuery query, CancellationToken ct)
    {
        return await sender.Send(query, ct);
    }

    /// <summary>
    /// The ACTIVE suppliers as (id, name, taxNumber) for dropdowns (the purchase order form in #12 and the supplier
    /// filter of the purchase order list, which the pharmacist also opens since #13). Not paged.
    /// </summary>
    [HttpGet("lookup")]
    [Authorize] // Polica (#23): every role; was "AdminOrManager", which gave the pharmacist a 403 on the PO list

    [ProducesResponseType(typeof(List<SupplierLookupQueryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<List<SupplierLookupQueryDto>> Lookup(CancellationToken ct)
    {
        return await sender.Send(new GetSuppliersLookupQuery(), ct);
    }

    /// <summary>
    /// Is this JIB still free? <c>GET api/suppliers/tax-number-available?value=4200000000012&amp;excludeId=5</c>
    /// (excludeId = the supplier being edited). For the Angular async validator; create and update check the same rule
    /// again. 400 when the value is not 13 digits.
    /// </summary>
    /// <remarks>
    /// Declared before "{id:int}" only for readability: the route "tax-number-available" could not match {id:int}
    /// anyway, because the int constraint accepts digits only.
    /// </remarks>
    [HttpGet("tax-number-available")]
    [Authorize(Policy = PolicyNames.Admin)]
    [ProducesResponseType(typeof(CheckTaxNumberAvailabilityQueryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<CheckTaxNumberAvailabilityQueryDto> TaxNumberAvailable(
        [FromQuery] CheckTaxNumberAvailabilityQuery query, CancellationToken ct)
    {
        return await sender.Send(query, ct);
    }

    /// <summary>
    /// One supplier; 404 if it does not exist.
    /// </summary>
    [HttpGet("{id:int}")]
    [Authorize(Policy = PolicyNames.AdminOrManager)]
    [ProducesResponseType(typeof(GetSupplierByIdQueryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    public async Task<GetSupplierByIdQueryDto> GetById(int id, CancellationToken ct)
    {
        return await sender.Send(new GetSupplierByIdQuery { Id = id }, ct);
    }

    /// <summary>
    /// Creates a supplier (administrator), always active. 201 with { id } and a Location header to GET {id}.
    /// A duplicate JIB returns 400 with a field error on "taxNumber".
    /// </summary>
    [HttpPost]
    [Authorize(Policy = PolicyNames.Admin)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult> Create([FromBody] CreateSupplierCommand command, CancellationToken ct)
    {
        var id = await sender.Send(command, ct);
        return CreatedAtAction(nameof(GetById), new { id }, new { id });
    }

    /// <summary>
    /// Updates a supplier's data (administrator). 204 on success. Does not change IsActive.
    /// </summary>
    [HttpPut("{id:int}")]
    [Authorize(Policy = PolicyNames.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    public async Task Update(int id, [FromBody] UpdateSupplierCommand command, CancellationToken ct)
    {
        // The Id comes from the route; the body cannot set it ([JsonIgnore] on the command).
        command.Id = id;
        await sender.Send(command, ct);
        // no return value → 204 No Content (EmptyResultToNoContentFilter)
    }

    /// <summary>
    /// Activates a supplier (administrator). 204 on success, also when it was already active.
    /// </summary>
    [HttpPost("{id:int}/activate")]
    [Authorize(Policy = PolicyNames.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    public async Task Activate(int id, CancellationToken ct)
    {
        await sender.Send(new SetSupplierActiveCommand { Id = id, IsActive = true }, ct);
    }

    /// <summary>
    /// Deactivates a supplier (administrator): it disappears from the lookup (the PO form). 204 on success.
    /// From #12 on: 409 while the supplier has a purchase order in status Sent or PartiallyReceived.
    /// </summary>
    [HttpPost("{id:int}/deactivate")]
    [Authorize(Policy = PolicyNames.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status409Conflict)]
    public async Task Deactivate(int id, CancellationToken ct)
    {
        await sender.Send(new SetSupplierActiveCommand { Id = id, IsActive = false }, ct);
    }
}
