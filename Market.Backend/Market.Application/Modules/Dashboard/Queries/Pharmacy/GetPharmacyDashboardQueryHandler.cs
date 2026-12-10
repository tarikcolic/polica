using Market.Application.Modules.Dashboard.Common;
using Market.Application.Modules.Settings.Common;
using Market.Application.Modules.Stock.Common;

namespace Market.Application.Modules.Dashboard.Queries.Pharmacy;

/// <summary>
/// Polica (#21): builds the pharmacy dashboard for the manager's OWN pharmacy: the cards (the same code as the chain
/// dashboard, scoped), the to-do counts and the low stock (the same query as the low stock list, #14).
/// </summary>
/// <remarks>
/// Acceptance criterion "manager sees only their pharmacy": the PharmacyId is read from the database for this request
/// (IAppCurrentUser.GetPharmacyIdAsync, #8) and every query below filters by it; the request has no pharmacy parameter.
/// Every count runs in SQL (COUNT / SUM); nothing is loaded and counted in memory.
/// </remarks>
public sealed class GetPharmacyDashboardQueryHandler(
    IAppDbContext ctx,
    IAppCurrentUser currentUser,
    IAppSettingsService appSettings,
    TimeProvider timeProvider)
    : IRequestHandler<GetPharmacyDashboardQuery, GetPharmacyDashboardQueryDto>
{
    /// <summary>How many low stock rows the dashboard lists (the rest are behind the "all" link).</summary>
    private const int LowStockTopCount = 5;

    public async Task<GetPharmacyDashboardQueryDto> Handle(GetPharmacyDashboardQuery request, CancellationToken ct)
    {
        // Defense in depth: the endpoint has the "Manager" policy.
        if (!currentUser.IsManager)
            throw new MarketForbiddenException("Pregled apoteke vidi voditelj apoteke.");

        var pharmacyId = await currentUser.GetPharmacyIdAsync(ct)
            ?? throw new MarketForbiddenException("Niste dodijeljeni nijednoj apoteci.");

        var today = timeProvider.GetToday();

        var pharmacyName = await ctx.Pharmacies.AsNoTracking()
            .Where(x => x.Id == pharmacyId)
            .Select(x => x.Code + " " + x.Name)
            .FirstAsync(ct);

        // --- The cards, scoped to this pharmacy ---
        var cards = await ctx.GetCardsAsync(appSettings, pharmacyId, today, ct);

        // --- The to-do panel: four COUNTs ---
        var toDo = new PharmacyToDoDto
        {
            PendingWriteOffCount = await ctx.WriteOffs.AsNoTracking()
                .CountAsync(x => x.StockItem.PharmacyId == pharmacyId && x.Status == WriteOffStatus.Pending, ct),
            TransfersAwaitingApprovalCount = await ctx.StockTransfers.AsNoTracking()
                .CountAsync(x => x.ToPharmacyId == pharmacyId && x.Status == StockTransferStatus.Requested, ct),
            IncomingShipmentCount = await ctx.StockTransfers.AsNoTracking()
                .CountAsync(x => x.ToPharmacyId == pharmacyId && x.Status == StockTransferStatus.Shipped, ct),
            PurchaseOrdersAwaitingReceiptCount = await ctx.PurchaseOrders.AsNoTracking()
                .CountAsync(x => x.PharmacyId == pharmacyId
                                 && (x.Status == PurchaseOrderStatus.Sent || x.Status == PurchaseOrderStatus.PartiallyReceived), ct)
        };

        // --- Low stock: the #14 query for this pharmacy; COUNT for the number, TOP 5 for the panel ---
        var lowStock = ctx.BuildLowStockQuery(pharmacyId, today);

        return new GetPharmacyDashboardQueryDto
        {
            PharmacyId = pharmacyId,
            PharmacyName = pharmacyName,
            Cards = cards,
            ToDo = toDo,
            LowStockCount = await lowStock.CountAsync(ct),
            LowStockTop = await lowStock.Take(LowStockTopCount).ToListAsync(ct)
        };
    }
}
