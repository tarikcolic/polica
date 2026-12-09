using Market.Application.Modules.Transfers.Commands.Approve;
using Market.Application.Modules.Transfers.Commands.Cancel;
using Market.Application.Modules.Transfers.Commands.Receive;
using Market.Application.Modules.Transfers.Commands.Reject;
using Market.Application.Modules.Transfers.Commands.Request;
using Market.Application.Modules.Transfers.Commands.Ship;
using Market.Application.Modules.Transfers.Queries.List;
using Market.Application.Modules.Transfers.Queries.Source;
using Market.Shared.Constants;
using Market.Shared.Dtos;

namespace Market.API.Controllers;

/// <summary>
/// Polica (#18): transfers of packs of one batch between pharmacies (transferi): the request, the destination's decision
/// and the cancellation (#18), then shipping and receipt, the moment the stock really moves (#19).
/// </summary>
/// <remarks>
/// No logic here: every action builds a command or query and sends it through MediatR (ISender), which runs the
/// validator and then the handler in the Application layer.
/// Authorization (issue #18):
/// <list type="bullet">
/// <item>List: any logged-in user. The administrator reads the whole chain; a manager or pharmacist only transfers from
/// or to their own pharmacy (handler).</item>
/// <item>Source (step 1 of the stepper), request and cancel: "Manager"; the handlers also check that the batch belongs to
/// the manager's own pharmacy (the SOURCE).</item>
/// <item>Approve and reject: "Manager"; the handlers also check that the manager's pharmacy is the DESTINATION.</item>
/// <item>Ship (#19): "PharmacyStaff" (manager or pharmacist); the handler checks the pharmacy is the SOURCE.</item>
/// <item>Receive (#19): "PharmacyStaff"; the handler checks the pharmacy is the DESTINATION.</item>
/// </list>
/// Status transitions are separate POST actions (…/approve, …/reject, …/cancel, …/ship, …/receive), as for purchase orders (#12): each one
/// has its own rules, and a client can never jump to a status of its choice. There is no DELETE: a transfer is cancelled.
/// </remarks>
[ApiController]
[Route("api/transfers")]
public sealed class TransfersController(ISender sender) : ControllerBase
{
    /// <summary>
    /// One page of transfers, newest request first; optional filters: direction (1 Outgoing, 2 Incoming), status,
    /// pharmacyId (administrator).
    /// </summary>
    [HttpGet]
    [Authorize] // every role; the handler limits a manager or pharmacist to their own pharmacy
    [ProducesResponseType(typeof(PageResult<ListStockTransfersQueryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<PageResult<ListStockTransfersQueryDto>> List(
        [FromQuery] ListStockTransfersQuery query, CancellationToken ct)
    {
        return await sender.Send(query, ct);
    }

    /// <summary>
    /// The batch to move with its available quantity (step 1 of the stepper). 403 for a batch of another pharmacy;
    /// 404 when the stock item does not exist.
    /// </summary>
    [HttpGet("source/{stockItemId:int}")]
    [Authorize(Policy = PolicyNames.Manager)]
    [ProducesResponseType(typeof(GetTransferSourceQueryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    public async Task<GetTransferSourceQueryDto> Source(int stockItemId, CancellationToken ct)
    {
        return await sender.Send(new GetTransferSourceQuery { StockItemId = stockItemId }, ct);
    }

    /// <summary>
    /// Requests a transfer of a batch of the manager's own pharmacy (status Requested). 201 with { id }. 400 with field
    /// errors (quantity above the available packs, expired or recalled batch, inactive or same destination, no reason);
    /// 403 for another pharmacy's batch.
    /// </summary>
    /// <remarks>
    /// There is no "get one transfer" endpoint (the screen shows transfers only in the list), so the 201 carries no
    /// Location header; the body { id } is what the client uses, like the other create endpoints.
    /// The action is named Create, not Request: ControllerBase already has a property Request (the HTTP request).
    /// </remarks>
    [HttpPost]
    [Authorize(Policy = PolicyNames.Manager)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> Create([FromBody] RequestStockTransferCommand command, CancellationToken ct)
    {
        var id = await sender.Send(command, ct);
        return StatusCode(StatusCodes.Status201Created, new { id });
    }

    /// <summary>
    /// The destination manager approves (Requested → Approved). 204 on success; 403 for anyone else; 409 when it is no
    /// longer waiting for a decision or its batch has expired.
    /// </summary>
    [HttpPost("{id:int}/approve")]
    [Authorize(Policy = PolicyNames.Manager)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status409Conflict)]
    public async Task Approve(int id, CancellationToken ct)
    {
        await sender.Send(new ApproveStockTransferCommand { Id = id }, ct);
        // no return value → 204 No Content (EmptyResultToNoContentFilter)
    }

    /// <summary>
    /// The destination manager rejects (Requested → Rejected), with a required note in the body. 204 on success; 400
    /// without a note; 403 for anyone else; 409 when it is no longer waiting for a decision.
    /// </summary>
    [HttpPost("{id:int}/reject")]
    [Authorize(Policy = PolicyNames.Manager)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status409Conflict)]
    public async Task Reject(int id, [FromBody] RejectStockTransferCommand command, CancellationToken ct)
    {
        // The Id comes from the route; the body cannot set it ([JsonIgnore] on the command).
        command.Id = id;
        await sender.Send(command, ct);
    }

    /// <summary>
    /// The source manager cancels before shipping (Requested / Approved → Cancelled). 204 on success; 403 for anyone
    /// else; 409 when it was already shipped, received, rejected or cancelled.
    /// </summary>
    [HttpPost("{id:int}/cancel")]
    [Authorize(Policy = PolicyNames.Manager)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status409Conflict)]
    public async Task Cancel(int id, CancellationToken ct)
    {
        await sender.Send(new CancelStockTransferCommand { Id = id }, ct);
    }

    /// <summary>
    /// Polica (#19): a manager or pharmacist of the SOURCE ships an approved transfer (Approved → Shipped): the packs
    /// leave the source stock at once (TransferOut). 204 on success; 403 for anyone else; 409 when it is not Approved,
    /// the batch expired or was recalled, the shelf no longer has the packs, or the stock changed at the same moment.
    /// </summary>
    [HttpPost("{id:int}/ship")]
    [Authorize(Policy = PolicyNames.PharmacyStaff)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status409Conflict)]
    public async Task Ship(int id, CancellationToken ct)
    {
        await sender.Send(new ShipStockTransferCommand { Id = id }, ct);
    }

    /// <summary>
    /// Polica (#19): a manager or pharmacist of the DESTINATION receives a shipped transfer (Shipped → Received): the packs
    /// are added to the destination's stock of the same batch at the snapshot cost (TransferIn). 204 on success; 403 for
    /// anyone else; 409 when it is not Shipped or the rows changed at the same moment.
    /// </summary>
    [HttpPost("{id:int}/receive")]
    [Authorize(Policy = PolicyNames.PharmacyStaff)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status409Conflict)]
    public async Task Receive(int id, CancellationToken ct)
    {
        await sender.Send(new ReceiveStockTransferCommand { Id = id }, ct);
    }
}
