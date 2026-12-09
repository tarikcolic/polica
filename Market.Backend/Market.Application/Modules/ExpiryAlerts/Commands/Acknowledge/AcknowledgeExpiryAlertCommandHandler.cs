using Market.Application.Modules.Stock.Common;

namespace Market.Application.Modules.ExpiryAlerts.Commands.Acknowledge;

/// <summary>
/// Polica (#16): acknowledges one alert of the user's own pharmacy (issue #16: "Acknowledge action (pharmacist,
/// manager)"). 404 when it does not exist, 403 for another pharmacy's alert or for the administrator, 409 when it was
/// already acknowledged (ExpiryAlertEntity.Acknowledge).
/// </summary>
public sealed class AcknowledgeExpiryAlertCommandHandler(
    IAppDbContext ctx,
    IAppCurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<AcknowledgeExpiryAlertCommand, Unit>
{
    public async Task<Unit> Handle(AcknowledgeExpiryAlertCommand request, CancellationToken ct)
    {
        // A manager or pharmacist, with their pharmacy read from the database (#8). The administrator only reads alerts:
        // acknowledging means "I, at this pharmacy's shelves, know about it".
        var pharmacyId = await currentUser.GetStockStaffPharmacyIdAsync(ct);
        var userId = currentUser.UserId ?? throw new MarketUnauthorizedException("Korisnik nije prijavljen.");

        // TRACKED (no AsNoTracking): Acknowledge changes it and SaveChangesAsync writes the change. The stock item is
        // loaded with it only to know the pharmacy.
        var alert = await ctx.ExpiryAlerts
            .Include(x => x.StockItem)
            .FirstOrDefaultAsync(x => x.Id == request.Id, ct)
            ?? throw new MarketNotFoundException($"Upozorenje (ID={request.Id}) nije pronađeno.");

        if (alert.StockItem.PharmacyId != pharmacyId)
            throw new MarketForbiddenException("Nemate pristup ovom upozorenju.");

        // The entity method sets AcknowledgedAt / AcknowledgedById, or throws (409) when someone acknowledged it first.
        alert.Acknowledge(userId, timeProvider.GetUtcNow().UtcDateTime);

        await ctx.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
