namespace Market.Application.Modules.Transfers.Common;

/// <summary>
/// Polica (#18): the transfer rules that need the database or the current user, shared by the transfer handlers, so
/// each one is written once.
/// </summary>
/// <remarks>
/// Extension methods, like PurchaseOrderRuleChecks (#12): a handler calls
/// <c>await currentUser.GetTransferManagerPharmacyIdAsync(ct)</c>.
/// The status rules themselves (what may happen in which status) are NOT here; they are methods of StockTransferEntity
/// (Domain), because they need only the transfer itself.
/// </remarks>
public static class TransferRuleChecks
{
    /// <summary>
    /// Issue #18, roles: the DECISIONS about a transfer are made by a MANAGER: request and cancel by the source pharmacy's
    /// manager, approve and reject by the destination's. Returns the manager's own PharmacyId, read from the DATABASE for
    /// this request (IAppCurrentUser.GetPharmacyIdAsync, #8), never from the request body or the JWT. Each handler then
    /// compares it with the side of the transfer it acts for.
    /// (Ship and receive, #19, are physical work that a pharmacist does too: those handlers use
    /// StockAccess.GetStockStaffPharmacyIdAsync, manager OR pharmacist, instead.)
    /// </summary>
    /// <exception cref="MarketForbiddenException">Not a manager (the administrator only reads), or no pharmacy.</exception>
    public static async Task<int> GetTransferManagerPharmacyIdAsync(this IAppCurrentUser currentUser, CancellationToken ct)
    {
        // Defense in depth: the endpoints have the "Manager" policy; the handler checks the role again.
        if (!currentUser.IsManager)
            throw new MarketForbiddenException("Transfere traži, odobrava, odbija i otkazuje samo voditelj apoteke.");

        return await currentUser.GetPharmacyIdAsync(ct)
            ?? throw new MarketForbiddenException("Niste dodijeljeni nijednoj apoteci.");
    }

    /// <summary>
    /// Loads a transfer TRACKED (the handler changes it and saves), with its source stock item and batch: the source
    /// pharmacy is FromStockItem.PharmacyId, Approve() and Ship() check the batch's expiry and recall flag again, Ship()
    /// takes the packs off this (tracked) stock item, and Receive() puts them on a stock item of the same batch (#19).
    /// </summary>
    /// <exception cref="MarketNotFoundException">No such transfer (404).</exception>
    public static async Task<StockTransferEntity> LoadTransferForChangeAsync(
        this IAppDbContext ctx, int transferId, CancellationToken ct)
    {
        // No AsNoTracking: EF must notice what the entity's method changes, so SaveChangesAsync can write it (with the
        // RowVersion check, see StockTransferEntity.RowVersion).
        return await ctx.StockTransfers
            .Include(x => x.FromStockItem)
                .ThenInclude(x => x.Batch)
            .FirstOrDefaultAsync(x => x.Id == transferId, ct)
            ?? throw new MarketNotFoundException($"Transfer (ID={transferId}) nije pronađen.");
    }

    /// <summary>
    /// Transfers that still PROMISE packs of their stock item: Requested or Approved. The packs are still on the source
    /// shelf (they leave at Ship, #19), so a new request must not promise them a second time.
    /// Rejected and Cancelled promise nothing any more; Shipped and Received have already taken the packs off the shelf.
    /// An expression EF Core turns into SQL (WHERE Status IN (1, 2)), written once for every query that needs it.
    /// </summary>
    public static IQueryable<StockTransferEntity> WhereOpen(this IQueryable<StockTransferEntity> query) =>
        query.Where(x => x.Status == StockTransferStatus.Requested || x.Status == StockTransferStatus.Approved);

    /// <summary>
    /// How many packs of ONE stock item are already promised in open transfers: one SQL SUM over the index
    /// (FromStockItemId, Status). 0 when there are none (SUM over no rows is NULL in SQL, hence the int? and ?? 0).
    /// </summary>
    public static async Task<int> GetOpenTransferQuantityAsync(this IAppDbContext ctx, int stockItemId, CancellationToken ct)
    {
        return await ctx.StockTransfers
            .AsNoTracking()
            .Where(x => x.FromStockItemId == stockItemId)
            .WhereOpen()
            .SumAsync(x => (int?)x.Quantity, ct) ?? 0;
    }
}
