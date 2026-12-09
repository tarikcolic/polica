using Market.Application.Modules.Stock.Common;

namespace Market.Application.Modules.Stock.Commands.UpdateShelfLocation;

/// <summary>
/// Polica (#14): changes the shelf location of one stock item of the user's own pharmacy.
/// </summary>
/// <remarks>
/// Who may: the manager or a pharmacist of the pharmacy that holds the stock (they work on its shelves); the
/// administrator only reads (StockAccess.GetStockStaffPharmacyIdAsync). Another pharmacy's stock item → 403, the same
/// answer GetPurchaseOrderById (#12) gives for another pharmacy's order.
/// </remarks>
public sealed class UpdateShelfLocationCommandHandler(IAppDbContext ctx, IAppCurrentUser currentUser)
    : IRequestHandler<UpdateShelfLocationCommand, Unit>
{
    public async Task<Unit> Handle(UpdateShelfLocationCommand request, CancellationToken ct)
    {
        var pharmacyId = await currentUser.GetStockStaffPharmacyIdAsync(ct);

        // TRACKED (no AsNoTracking): the entity is changed and saved below.
        var stockItem = await ctx.StockItems.FirstOrDefaultAsync(x => x.Id == request.StockItemId, ct)
            ?? throw new MarketNotFoundException($"Stavka zalihe (ID={request.StockItemId}) nije pronađena.");

        if (stockItem.PharmacyId != pharmacyId)
            throw new MarketForbiddenException("Nemate pristup zalihama druge apoteke.");

        // The entity method trims, turns "" into null and guards the length (Domain rule).
        stockItem.SetShelfLocation(request.ShelfLocation);

        // UPDATE StockItems SET ShelfLocation = … WHERE Id = … AND RowVersion = @original: if a dispense (#15) changed
        // the row in the meantime, EF throws DbUpdateConcurrencyException and MarketExceptionHandler answers 409.
        await ctx.SaveChangesAsync(ct);

        return Unit.Value;
    }
}
