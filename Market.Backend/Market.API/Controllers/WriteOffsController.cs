using Market.Application.Modules.WriteOffs.Commands.Approve;
using Market.Application.Modules.WriteOffs.Commands.Propose;
using Market.Application.Modules.WriteOffs.Commands.Reject;
using Market.Application.Modules.WriteOffs.Queries.List;
using Market.Application.Modules.WriteOffs.Queries.Losses;
using Market.Application.Modules.WriteOffs.Queries.Source;
using Market.Shared.Constants;
using Market.Shared.Dtos;

namespace Market.API.Controllers;

/// <summary>
/// Polica (#20): write-offs with the manager's approval (otpisi): the proposal, the decision and the loss report.
/// </summary>
/// <remarks>
/// No logic here: every action builds a command or query and sends it through MediatR (ISender), which runs the
/// validator and then the handler in the Application layer.
/// Authorization (issue #20):
/// <list type="bullet">
/// <item>List: any logged-in user; a manager or pharmacist sees their own pharmacy, the administrator the chain.</item>
/// <item>Source (the propose dialog) and propose: "PharmacyStaff" (pharmacist or manager); the handlers also check that
/// the batch is in the user's own pharmacy.</item>
/// <item>Approve and reject: "Manager"; the handlers also check that it is the manager of the write-off's pharmacy.
/// A pharmacist gets 403 (acceptance criterion).</item>
/// <item>Loss report: "AdminOrManager".</item>
/// </list>
/// Status transitions are separate POST actions (…/approve, …/reject), as for transfers (#18). There is no DELETE: a
/// write-off is a record of a loss (or of a refused proposal).
/// </remarks>
[ApiController]
[Route("api/write-offs")]
public sealed class WriteOffsController(ISender sender) : ControllerBase
{
    /// <summary>One page of write-offs, newest proposal first; optional filters: status, pharmacyId (administrator).</summary>
    [HttpGet]
    [Authorize]
    [ProducesResponseType(typeof(PageResult<ListWriteOffsQueryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    public async Task<PageResult<ListWriteOffsQueryDto>> List([FromQuery] ListWriteOffsQuery query, CancellationToken ct)
    {
        return await sender.Send(query, ct);
    }

    /// <summary>
    /// The loss report: approved write-offs in a month range (default: the last 12 months), optionally of one pharmacy
    /// (administrator) and one reason, with the total loss in KM. 403 for a pharmacist.
    /// </summary>
    [HttpGet("losses")]
    [Authorize(Policy = PolicyNames.AdminOrManager)]
    [ProducesResponseType(typeof(GetLossReportQueryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<GetLossReportQueryDto> Losses([FromQuery] GetLossReportQuery query, CancellationToken ct)
    {
        return await sender.Send(query, ct);
    }

    /// <summary>The batch for the propose dialog with its available quantity. 403 for another pharmacy's batch.</summary>
    [HttpGet("source/{stockItemId:int}")]
    [Authorize(Policy = PolicyNames.PharmacyStaff)]
    [ProducesResponseType(typeof(GetWriteOffSourceQueryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    public async Task<GetWriteOffSourceQueryDto> Source(int stockItemId, CancellationToken ct)
    {
        return await sender.Send(new GetWriteOffSourceQuery { StockItemId = stockItemId }, ct);
    }

    /// <summary>
    /// Proposes a write-off of a batch of the user's own pharmacy (status Pending). 201 with { id }. 400 with field errors
    /// (quantity above what is available, unknown reason, missing note for a reason that requires it); 403 for another
    /// pharmacy's batch.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = PolicyNames.PharmacyStaff)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> Propose([FromBody] ProposeWriteOffCommand command, CancellationToken ct)
    {
        var id = await sender.Send(command, ct);
        // No "get one write-off" endpoint (the screens show them in the list), so no Location header; the body is used.
        return StatusCode(StatusCodes.Status201Created, new { id });
    }

    /// <summary>
    /// The manager approves (Pending → Approved): the packs leave the shelf and the loss is valued. 204 on success; 403
    /// for anyone else; 409 when it is no longer pending or the shelf no longer has the packs.
    /// </summary>
    [HttpPost("{id:int}/approve")]
    [Authorize(Policy = PolicyNames.Manager)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status409Conflict)]
    public async Task Approve(int id, CancellationToken ct)
    {
        await sender.Send(new ApproveWriteOffCommand { Id = id }, ct);
    }

    /// <summary>
    /// The manager rejects (Pending → Rejected) with a required note. 204 on success; 400 without a note; 403 for anyone
    /// else; 409 when it is no longer pending.
    /// </summary>
    [HttpPost("{id:int}/reject")]
    [Authorize(Policy = PolicyNames.Manager)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status409Conflict)]
    public async Task Reject(int id, [FromBody] RejectWriteOffCommand command, CancellationToken ct)
    {
        // The Id comes from the route; the body cannot set it ([JsonIgnore] on the command).
        command.Id = id;
        await sender.Send(command, ct);
    }
}
