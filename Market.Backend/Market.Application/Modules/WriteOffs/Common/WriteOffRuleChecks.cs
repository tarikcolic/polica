namespace Market.Application.Modules.WriteOffs.Common;

/// <summary>
/// Polica (#20): the write-off rules that need the database or the current user, shared by the write-off handlers, so
/// each one is written once (like TransferRuleChecks, #18).
/// </summary>
/// <remarks>
/// The status rules themselves (what may happen in which status) are NOT here; they are methods of WriteOffEntity
/// (Domain), because they need only the write-off and its stock item.
/// Who proposes is checked with StockAccess.GetStockStaffPharmacyIdAsync (manager OR pharmacist, #14).
/// </remarks>
public static class WriteOffRuleChecks
{
    /// <summary>
    /// Issue #20: "only the manager of the pharmacy decides". Returns the manager's own PharmacyId, read from the DATABASE
    /// for this request (#8); the handler then compares it with the pharmacy of the write-off's stock item.
    /// </summary>
    /// <exception cref="MarketForbiddenException">Not a manager (pharmacist, administrator), or no pharmacy (403).</exception>
    public static async Task<int> GetWriteOffManagerPharmacyIdAsync(this IAppCurrentUser currentUser, CancellationToken ct)
    {
        // Defense in depth: the endpoints have the "Manager" policy; the handler checks the role again.
        if (!currentUser.IsManager)
            throw new MarketForbiddenException("Otpis odobrava ili odbija samo voditelj apoteke.");

        return await currentUser.GetPharmacyIdAsync(ct)
            ?? throw new MarketForbiddenException("Niste dodijeljeni nijednoj apoteci.");
    }

    /// <summary>
    /// Loads a write-off TRACKED (the handler changes it and saves), with its stock item: the pharmacy is
    /// StockItem.PharmacyId, and Approve() checks and decrements this (tracked) stock item.
    /// </summary>
    /// <exception cref="MarketNotFoundException">No such write-off (404).</exception>
    public static async Task<WriteOffEntity> LoadWriteOffForChangeAsync(
        this IAppDbContext ctx, int writeOffId, CancellationToken ct)
    {
        // No AsNoTracking: EF must notice what the entity's method changes (write-off AND stock item), so one
        // SaveChangesAsync writes both, each with its RowVersion check.
        return await ctx.WriteOffs
            .Include(x => x.StockItem)
            .FirstOrDefaultAsync(x => x.Id == writeOffId, ct)
            ?? throw new MarketNotFoundException($"Otpis (ID={writeOffId}) nije pronađen.");
    }

    /// <summary>
    /// How many packs of ONE stock item are already proposed in Pending write-offs: one SQL SUM over the index
    /// (StockItemId, Status). 0 when there are none (SUM over no rows is NULL in SQL, hence the int? and ?? 0).
    /// Issue #20: "two pending proposals must not add up to more than the shelf holds".
    /// </summary>
    public static async Task<int> GetPendingWriteOffQuantityAsync(
        this IAppDbContext ctx, int stockItemId, CancellationToken ct)
    {
        return await ctx.WriteOffs
            .AsNoTracking()
            .Where(x => x.StockItemId == stockItemId && x.Status == WriteOffStatus.Pending)
            .SumAsync(x => (int?)x.Quantity, ct) ?? 0;
    }
}
