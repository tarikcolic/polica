using Market.Application.Modules.Stock.Common;
using Market.Application.Modules.Transfers.Common;

namespace Market.Application.Modules.Transfers.Commands.Receive;

/// <summary>
/// Polica (#19): receives a shipped transfer in the destination pharmacy. Finds or creates the destination's stock item
/// of the SAME batch, adds the packs at the cost frozen at Ship (weighted average, the #13 method), marks the transfer
/// Received and writes a StockMovement (TransferIn), all in ONE SaveChangesAsync.
/// </summary>
/// <remarks>
/// Answers: 404 no such transfer; 403 for anyone who is not a manager or pharmacist of the DESTINATION pharmacy; 409 when
/// it is not Shipped (not sent yet, or already received) or when someone changed the same rows at the same moment.
///
/// Why "find or create": the destination may already hold packs of this lot (an earlier transfer, or the same lot from
/// the supplier), and the unique index (PharmacyId, BatchId) of StockItems allows only one row per pair; then the packs
/// are added to that row and its average cost is recomputed. Otherwise a new stock item is created for the SAME Batch
/// row, so the lot number and expiry date stay exactly what they were in the source (acceptance criterion of #19).
/// The batch's expiry and recall flag are NOT checked here (see StockTransferEntity.Receive): the packs are already here.
/// </remarks>
public sealed class ReceiveStockTransferCommandHandler(
    IAppDbContext ctx,
    IAppCurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<ReceiveStockTransferCommand, Unit>
{
    public async Task<Unit> Handle(ReceiveStockTransferCommand request, CancellationToken ct)
    {
        // Issue #19, roles: "Receive: pharmacist or manager of the destination pharmacy". PharmacyId from the DATABASE (#8).
        var pharmacyId = await currentUser.GetStockStaffPharmacyIdAsync(ct);
        var userId = currentUser.UserId ?? throw new MarketUnauthorizedException("Korisnik nije prijavljen.");

        // Tracked, with the source stock item and its batch: the batch is what the destination stock item points to.
        var transfer = await ctx.LoadTransferForChangeAsync(request.Id, ct);

        if (transfer.ToPharmacyId != pharmacyId)
            throw new MarketForbiddenException("Transfer zaprima voditelj ili farmaceut odredišne apoteke.");

        // Checked before the stock item is looked up (and maybe created), so a transfer that is not on the road gets its
        // 409 at once; Receive() checks the same rule again as the entity's own guard.
        if (transfer.Status != StockTransferStatus.Shipped)
            throw new MarketConflictException("Zaprimiti se može samo otpremljen transfer (status Otpremljen).");

        // The destination's stock item of the same batch, TRACKED (Receive changes its quantity and average cost, and
        // its RowVersion catches a dispense in the destination at the same moment).
        var destinationStockItem = await ctx.StockItems
            .FirstOrDefaultAsync(x => x.PharmacyId == transfer.ToPharmacyId && x.BatchId == transfer.FromStockItem.BatchId, ct);

        if (destinationStockItem is null)
        {
            // First packs of this lot in the destination: a new, empty stock item of the SAME Batch row (Quantity 0);
            // Receive below fills it, and its average cost becomes the snapshot cost.
            destinationStockItem = StockItemEntity.Create(transfer.ToPharmacyId, transfer.FromStockItem.Batch);
            ctx.StockItems.Add(destinationStockItem);
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        // Adds the packs at UnitCostSnapshot (weighted average) and marks the transfer Received.
        transfer.Receive(destinationStockItem, userId, nowUtc);

        // The stock log entry of the destination: +Quantity, linked to the same transfer (issue #19: "StockMovement
        // TransferIn"). The stock item may be new (Id 0); EF Core fills the FK from the navigation.
        ctx.StockMovements.Add(StockMovementEntity.ForTransferIn(destinationStockItem, transfer, userId, nowUtc));

        try
        {
            // ONE SaveChangesAsync = one transaction: the transfer, the (new or changed) stock item and the movement.
            await ctx.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            // Another user received the same transfer, or changed the destination stock item, a moment earlier.
            throw new MarketBusinessRuleException("transfer.receive.changed",
                "Transfer ili zaliha su se u međuvremenu promijenili (npr. drugi korisnik je već zaprimio ovaj " +
                "transfer). Ništa nije zaprimljeno; osvježite listu i pokušajte ponovo.", ex);
        }

        return Unit.Value;
    }
}
