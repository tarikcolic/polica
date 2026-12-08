using Market.Application.Modules.GoodsReceipts.Commands.Receive;
using Market.Application.Modules.PurchaseOrders.Commands.Cancel;
using Market.Application.Modules.PurchaseOrders.Commands.Create;
using Market.Application.Modules.PurchaseOrders.Commands.Send;
using Market.Application.Modules.PurchaseOrders.Commands.Update;
using Market.Application.Modules.PurchaseOrders.Queries.GetById;
using Market.Application.Modules.PurchaseOrders.Queries.List;
using Market.Shared.Constants;
using Market.Shared.Dtos;

namespace Market.API.Controllers;

/// <summary>
/// Polica (#12): purchase orders (narudžbe dobavljačima) with their status transitions.
/// </summary>
/// <remarks>
/// No logic here: every action builds a command or query and sends it through MediatR (ISender), which runs the
/// validator and then the handler in the Application layer.
/// Authorization (issue #12):
/// <list type="bullet">
/// <item>List and get by id: any logged-in user (since #13 the pharmacist reads orders to receive goods). The
/// administrator reads the whole chain, a manager or pharmacist only their own pharmacy (checked in the handlers).</item>
/// <item>Create, update, send, cancel: "Manager". The administrator only reads; the handlers also check that the order
/// belongs to the manager's own pharmacy.</item>
/// <item>Goods receipt (#13): "PharmacyStaff" (manager or pharmacist of the order's pharmacy).</item>
/// </list>
/// Status transitions are separate POST actions (…/send, …/cancel) instead of a PUT with a new status: each one has its
/// own rules, and a client can never jump to any status it likes. There is no DELETE: an order is cancelled.
/// </remarks>
[ApiController]
[Route("api/purchase-orders")]
public sealed class PurchaseOrdersController(ISender sender) : ControllerBase
{
    /// <summary>
    /// One page of purchase orders, newest first; optional filters: status, supplierId, pharmacyId (administrator),
    /// createdFrom, createdTo ("yyyy-MM-dd", inclusive).
    /// </summary>
    [HttpGet]
    [Authorize] // every role; the handler limits a manager or pharmacist to their own pharmacy
    [ProducesResponseType(typeof(PageResult<ListPurchaseOrdersQueryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<PageResult<ListPurchaseOrdersQueryDto>> List(
        [FromQuery] ListPurchaseOrdersQuery query, CancellationToken ct)
    {
        return await sender.Send(query, ct);
    }

    /// <summary>
    /// One order with its lines; 404 if it does not exist, 403 for another pharmacy's order.
    /// </summary>
    [HttpGet("{id:int}")]
    [Authorize] // every role; 403 for another pharmacy's order (handler)
    [ProducesResponseType(typeof(GetPurchaseOrderByIdQueryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    public async Task<GetPurchaseOrderByIdQueryDto> GetById(int id, CancellationToken ct)
    {
        return await sender.Send(new GetPurchaseOrderByIdQuery { Id = id }, ct);
    }

    /// <summary>
    /// Creates a DRAFT for the manager's own pharmacy. 201 with { id } and a Location header to GET {id}.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = PolicyNames.Manager)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult> Create([FromBody] CreatePurchaseOrderCommand command, CancellationToken ct)
    {
        var id = await sender.Send(command, ct);
        return CreatedAtAction(nameof(GetById), new { id }, new { id });
    }

    /// <summary>
    /// Replaces header and lines of a draft. 204 on success; 409 when the order is no longer a draft.
    /// </summary>
    [HttpPut("{id:int}")]
    [Authorize(Policy = PolicyNames.Manager)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status409Conflict)]
    public async Task Update(int id, [FromBody] UpdatePurchaseOrderCommand command, CancellationToken ct)
    {
        // The Id comes from the route; the body cannot set it ([JsonIgnore] on the command).
        command.Id = id;
        await sender.Send(command, ct);
        // no return value → 204 No Content (EmptyResultToNoContentFilter)
    }

    /// <summary>
    /// Sends a draft to the supplier (Draft → Sent). 204 on success; 409 when it is not a draft, the expected date has
    /// passed, or the supplier / a medication has been deactivated meanwhile.
    /// </summary>
    [HttpPost("{id:int}/send")]
    [Authorize(Policy = PolicyNames.Manager)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status409Conflict)]
    public async Task Send(int id, CancellationToken ct)
    {
        await sender.Send(new SendPurchaseOrderCommand { Id = id }, ct);
    }

    /// <summary>
    /// Cancels an order (from Draft, or from Sent while nothing has been received). 204 on success; 409 otherwise.
    /// </summary>
    [HttpPost("{id:int}/cancel")]
    [Authorize(Policy = PolicyNames.Manager)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status409Conflict)]
    public async Task Cancel(int id, CancellationToken ct)
    {
        await sender.Send(new CancelPurchaseOrderCommand { Id = id }, ct);
    }

    /// <summary>
    /// Polica (#13): posts a goods receipt (one delivery note, one or more batch rows) against a Sent or
    /// PartiallyReceived order. 204 on success. 400 with field errors per row (dates, minimum shelf life, over-delivery,
    /// a known lot with other dates); 409 when the order is not open or someone received it at the same moment.
    /// Nothing is saved unless every row is accepted.
    /// </summary>
    [HttpPost("{id:int}/receipts")]
    [Authorize(Policy = PolicyNames.PharmacyStaff)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status409Conflict)]
    public async Task Receive(int id, [FromBody] ReceiveGoodsCommand command, CancellationToken ct)
    {
        // The order Id comes from the route; the body cannot set it ([JsonIgnore] on the command).
        command.PurchaseOrderId = id;
        await sender.Send(command, ct);
    }
}
