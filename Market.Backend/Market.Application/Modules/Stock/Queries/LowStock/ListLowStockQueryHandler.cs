using Market.Application.Modules.Medications.Common;
using Market.Application.Modules.Stock.Common;

namespace Market.Application.Modules.Stock.Queries.LowStock;

/// <summary>
/// Polica (#14): the low stock list: medications whose total NON-EXPIRED quantity in a pharmacy is below MinStockLevel.
/// </summary>
/// <remarks>
/// Why the query starts from the MEDICATIONS and not from the stock items: the most urgent case is a medication the
/// pharmacy has no packs of at all (never received, or everything sold or expired). It has no StockItem row in that
/// pharmacy, or only rows with 0 / expired packs, so a query over StockItems would never list it.
/// So the query takes every (pharmacy, medication) pair that has a minimum (CROSS JOIN), and LEFT JOINs the usable packs
/// of each pair, added up once with GROUP BY; a pair without a match has 0.
///
/// One SQL statement (plus the COUNT for the paginator):
/// <code>
/// SELECT p.Code + ' ' + p.Name, m.Name, …, COALESCE(u.Quantity, 0) AS AvailableQuantity, …
/// FROM Pharmacies p
/// CROSS JOIN Medications m                              -- every pair (only active medications with a minimum)
/// LEFT JOIN (SELECT s.PharmacyId, b.MedicationId, SUM(s.Quantity) AS Quantity
///            FROM StockItems s JOIN Batches b ON …
///            WHERE b.ExpiryDate &gt; @today AND b.IsRecalled = 0
///            GROUP BY s.PharmacyId, b.MedicationId) u  -- usable packs per pair, computed once
///        ON u.PharmacyId = p.Id AND u.MedicationId = m.Id
/// WHERE … AND COALESCE(u.Quantity, 0) &lt; m.MinStockLevel
/// ORDER BY m.MinStockLevel - COALESCE(u.Quantity, 0) DESC, m.Name …
/// </code>
/// (A first version used a SUM subquery per row inside "let"; EF Core copies a "let" into every place it is used, so
/// the same subquery appeared four times in the SQL. The GROUP BY + LEFT JOIN computes it once.)
/// For a manager or pharmacist "every pharmacy" is just their own one, so the CROSS JOIN is one pharmacy × the
/// medications with a minimum.
/// </remarks>
public sealed class ListLowStockQueryHandler(IAppDbContext ctx, IAppCurrentUser currentUser, TimeProvider timeProvider)
    : IRequestHandler<ListLowStockQuery, PageResult<ListLowStockQueryDto>>
{
    public async Task<PageResult<ListLowStockQueryDto>> Handle(ListLowStockQuery request, CancellationToken ct)
    {
        // Scoping (issue #14): null = whole chain (administrator, no pharmacy chosen).
        var pharmacyId = await currentUser.GetVisiblePharmacyIdAsync(request.PharmacyId, ct);
        var today = timeProvider.GetToday();

        // Which pharmacies: the chosen / own one; for the whole chain only the ACTIVE pharmacies (#7), because a
        // closed pharmacy does not need to restock.
        var pharmacies = ctx.Pharmacies.AsNoTracking();
        pharmacies = pharmacyId is not null
            ? pharmacies.Where(p => p.Id == pharmacyId)
            : pharmacies.Where(p => p.IsActive);

        // Which medications: active ones (an inactive one is no longer ordered, #10) with a minimum (0 = no minimum).
        var medications = ctx.Medications.AsNoTracking().Where(m => m.IsActive && m.MinStockLevel > 0);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var namePart = request.Search.Trim().ToLower();
            var atcPrefix = MedicationRuleChecks.NormalizeAtcCode(request.Search);
            medications = medications.Where(m => m.Name.ToLower().Contains(namePart) || m.AtcCode.StartsWith(atcPrefix));
        }

        // Usable packs per (pharmacy, medication), added up ONCE with GROUP BY. "Usable" = not expired (days left > 0,
        // the same rule as the red "Istekla" badge, ExpiryAlertRules) and not recalled (#13). Only the visible pharmacy
        // is added up when there is one, not the whole chain.
        var usableStock = ctx.StockItems.AsNoTracking()
            .Where(s => s.Batch.ExpiryDate > today && !s.Batch.IsRecalled);

        if (pharmacyId is not null)
            usableStock = usableStock.Where(s => s.PharmacyId == pharmacyId);

        var usableTotals = usableStock
            .GroupBy(s => new { s.PharmacyId, s.Batch.MedicationId })
            .Select(g => new { g.Key.PharmacyId, g.Key.MedicationId, Quantity = g.Sum(s => s.Quantity) });

        // Query syntax, because "from … from …" (CROSS JOIN), "join … into … DefaultIfEmpty()" (LEFT JOIN) and "let"
        // read more clearly here than method calls.
        // LEFT JOIN, not INNER: a (pharmacy, medication) pair with no usable packs has NO row in usableTotals, and it is
        // exactly the pair this list must show. Without a match the joined columns are NULL, so u.Quantity is read as
        // int? (the cast) and ?? 0 turns NULL into 0 (COALESCE(u.Quantity, 0) in SQL). Reading it as a plain int would
        // fail on the missing row ("Nullable object must have a value").
        var rows =
            from p in pharmacies
            from m in medications
            join u in usableTotals
                on new { PharmacyId = p.Id, MedicationId = m.Id } equals new { u.PharmacyId, u.MedicationId }
                into matches
            from u in matches.DefaultIfEmpty()
            let available = (int?)u.Quantity ?? 0
            where available < m.MinStockLevel
            // The biggest shortage first (what is missing most should be ordered first), then alphabetically;
            // m.Id / p.Id as the last tie-breakers keep the order stable between pages.
            orderby m.MinStockLevel - available descending, m.Name, m.Strength, p.Code, m.Id, p.Id
            select new ListLowStockQueryDto
            {
                PharmacyId = p.Id,
                PharmacyName = p.Code + " " + p.Name,
                MedicationId = m.Id,
                MedicationName = m.Name,
                MedicationStrength = m.Strength,
                AtcCode = m.AtcCode,
                AvailableQuantity = available,
                MinStockLevel = m.MinStockLevel,
                Shortage = m.MinStockLevel - available
            };

        // Two SQL queries: COUNT(*) for the total, then the page (OFFSET/FETCH).
        return await PageResult<ListLowStockQueryDto>.FromQueryableAsync(rows, request.Paging, ct);
    }
}
