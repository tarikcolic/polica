using Market.Application.Modules.Transfers.Common;

namespace Market.Application.Modules.Transfers.Commands.Reject;

/// <summary>
/// Polica (#18): the destination manager rejects a transfer, with a note. 404 when it does not exist, 403 for anyone
/// who is not the destination pharmacy's manager, 409 when it is not waiting for a decision any more
/// (StockTransferEntity.Reject).
/// </summary>
/// <remarks>
/// The decision (who and when) is stored in ApprovedAt / ApprovedById, and the note in RejectionNote; see the remarks of
/// StockTransferEntity. Stock does not change.
/// </remarks>
public sealed class RejectStockTransferCommandHandler(
    IAppDbContext ctx,
    IAppCurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<RejectStockTransferCommand, Unit>
{
    public async Task<Unit> Handle(RejectStockTransferCommand request, CancellationToken ct)
    {
        var pharmacyId = await currentUser.GetTransferManagerPharmacyIdAsync(ct);
        var userId = currentUser.UserId ?? throw new MarketUnauthorizedException("Korisnik nije prijavljen.");

        var transfer = await ctx.LoadTransferForChangeAsync(request.Id, ct);

        // Issue #18: approve and reject belong to the manager of the DESTINATION pharmacy.
        if (transfer.ToPharmacyId != pharmacyId)
            throw new MarketForbiddenException("Transfer odobrava ili odbija voditelj odredišne apoteke.");

        // The validator already guaranteed a note; the entity checks the status (409) and stores the trimmed note.
        transfer.Reject(userId, timeProvider.GetUtcNow().UtcDateTime, request.RejectionNote!);

        await ctx.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
