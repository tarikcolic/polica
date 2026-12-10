using Market.Application.Modules.WriteOffs.Common;

namespace Market.Application.Modules.WriteOffs.Commands.Reject;

/// <summary>
/// Polica (#20): the manager rejects a write-off proposal. 404 when it does not exist, 403 for anyone who is not the
/// manager of its pharmacy, 409 when it is no longer Pending (WriteOffEntity.Reject). Stock does not change: only the
/// write-off row is updated (with its RowVersion check).
/// </summary>
public sealed class RejectWriteOffCommandHandler(
    IAppDbContext ctx,
    IAppCurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<RejectWriteOffCommand, Unit>
{
    public async Task<Unit> Handle(RejectWriteOffCommand request, CancellationToken ct)
    {
        var pharmacyId = await currentUser.GetWriteOffManagerPharmacyIdAsync(ct);
        var userId = currentUser.UserId ?? throw new MarketUnauthorizedException("Korisnik nije prijavljen.");

        var writeOff = await ctx.LoadWriteOffForChangeAsync(request.Id, ct);

        if (writeOff.StockItem.PharmacyId != pharmacyId)
            throw new MarketForbiddenException("Otpis odbija voditelj apoteke u kojoj je serija.");

        // The entity decides whether rejecting is allowed in the current status (MarketDomainException → 409).
        writeOff.Reject(userId, timeProvider.GetUtcNow().UtcDateTime, request.RejectionNote);

        // One UPDATE with "WHERE RowVersion = @original": if it was approved meanwhile, 409 instead of overwriting.
        await ctx.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
