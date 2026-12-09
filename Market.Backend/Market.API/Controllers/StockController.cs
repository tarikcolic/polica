using Market.Application.Modules.Stock.Commands.UpdateShelfLocation;
using Market.Application.Modules.Stock.Queries.List;
using Market.Application.Modules.Stock.Queries.LowStock;
using Market.Application.Modules.Stock.Queries.TransferSuggestions;
using Market.Shared.Constants;
using Market.Shared.Dtos;

namespace Market.API.Controllers;

/// <summary>
/// Polica (#14): the stock overview of a pharmacy (pregled zaliha): every batch on the shelves, the low stock list and
/// the shelf location of a stock item.
/// </summary>
/// <remarks>
/// No logic here: every action builds a command or query and sends it through MediatR (ISender), which runs the
/// validator and then the handler in the Application layer.
/// Authorization (issue #14):
/// <list type="bullet">
/// <item>Both lists: any logged-in user. The HANDLERS limit a manager or pharmacist to their own pharmacy; the
/// administrator sees the whole chain and may filter by pharmacy (StockAccess.GetVisiblePharmacyIdAsync).</item>
/// <item>Shelf location: "PharmacyStaff" (manager or pharmacist); the handler also checks that the stock item belongs to
/// their pharmacy. The administrator only reads.</item>
/// <item>Transfer suggestions (#17): "AdminOrManager"; the handler also checks that a manager works in the stock item's
/// (source) pharmacy. A pharmacist gets 403: requesting a transfer is the manager's decision (#18).</item>
/// </list>
/// Stock quantities are never changed here: they change only through documents (goods receipt #13, dispense #15,
/// transfers #19, write-offs #20), each with its StockMovement.
/// </remarks>
[ApiController]
[Route("api/stock")]
public sealed class StockController(ISender sender) : ControllerBase
{
    /// <summary>
    /// One page of stock items (one row per batch in a pharmacy) with days left and alert level; optional filters:
    /// search (medication name, ATC prefix, lot prefix), expiryTo ("yyyy-MM-dd", inclusive), alertLevel (1 First,
    /// 2 Second, 3 Expired), includeZeroQuantity, pharmacyId (administrator); sortBy, sortDescending.
    /// </summary>
    [HttpGet]
    [Authorize] // every role; the handler limits a manager or pharmacist to their own pharmacy
    [ProducesResponseType(typeof(PageResult<ListStockQueryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<PageResult<ListStockQueryDto>> List([FromQuery] ListStockQuery query, CancellationToken ct)
    {
        return await sender.Send(query, ct);
    }

    /// <summary>
    /// One page of medications whose usable (non-expired, not recalled) quantity is below MinStockLevel, biggest shortage
    /// first; optional filters: search, pharmacyId (administrator).
    /// </summary>
    [HttpGet("low-stock")]
    [Authorize] // every role; scoped in the handler like the list above
    [ProducesResponseType(typeof(PageResult<ListLowStockQueryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<PageResult<ListLowStockQueryDto>> LowStock(
        [FromQuery] ListLowStockQuery query, CancellationToken ct)
    {
        return await sender.Send(query, ct);
    }

    /// <summary>
    /// Polica (#17): where this batch could go. The other active pharmacies that dispensed its medication in the last
    /// TransferSuggestionLookbackDays days (Settings), highest consumption first, at most 5, each with its usable stock
    /// and the packs it is expected to sell before the batch expires. An empty list = no demand elsewhere.
    /// 403 for a pharmacist or a manager of another pharmacy; 404 when the stock item does not exist.
    /// </summary>
    [HttpGet("{id:int}/transfer-suggestions")]
    [Authorize(Policy = PolicyNames.AdminOrManager)]
    [ProducesResponseType(typeof(GetTransferSuggestionsQueryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    public async Task<GetTransferSuggestionsQueryDto> TransferSuggestions(int id, CancellationToken ct)
    {
        return await sender.Send(new GetTransferSuggestionsQuery { StockItemId = id }, ct);
    }

    /// <summary>
    /// Sets or clears the shelf location of a stock item of the user's own pharmacy. 204 on success; 400 when too long;
    /// 403 for the administrator or another pharmacy's stock; 404 when the stock item does not exist.
    /// </summary>
    [HttpPut("{id:int}/shelf-location")]
    [Authorize(Policy = PolicyNames.PharmacyStaff)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status409Conflict)]
    public async Task UpdateShelfLocation(int id, [FromBody] UpdateShelfLocationCommand command, CancellationToken ct)
    {
        // The Id comes from the route; the body cannot set it ([JsonIgnore] on the command).
        command.StockItemId = id;
        await sender.Send(command, ct);
        // no return value → 204 No Content (EmptyResultToNoContentFilter)
    }
}
