using Market.Application.Modules.Medications.Common;
using Market.Application.Modules.Stock.Common;

namespace Market.Application.Modules.Dispensing.Queries.DispensableMedications;

/// <summary>
/// Polica (#15): the first <c>Limit</c> active medications matching the text that have usable packs in the user's
/// pharmacy, with that quantity.
/// </summary>
/// <remarks>
/// One SQL statement (it runs on every pause in typing, so it must be cheap):
/// <code>
/// SELECT TOP(@limit) m.Id, m.Name, …, u.Quantity AS AvailableQuantity
/// FROM Medications m
/// JOIN (SELECT b.MedicationId, SUM(s.Quantity) AS Quantity
///       FROM StockItems s JOIN Batches b ON s.BatchId = b.Id
///       WHERE s.PharmacyId = @pharmacy AND s.Quantity &gt; 0 AND b.ExpiryDate &gt; @today AND b.IsRecalled = 0
///       GROUP BY b.MedicationId) u ON u.MedicationId = m.Id
/// WHERE m.IsActive = 1 AND (LOWER(m.Name) LIKE '%…%' OR m.AtcCode LIKE '…%')
/// ORDER BY m.Name, m.Strength, m.Id
/// </code>
/// An INNER join on purpose: a medication with no usable packs has no row in the grouped subquery, so it is not offered
/// (the low stock list of #14 uses a LEFT join because it must show exactly those).
/// "Usable" here (ExpiryDate &gt; today, not recalled) is the same rule as FefoAllocator.IsUsable in the Domain, written
/// out because SQL cannot call a C# method; so the quantity shown in the form is what the allocator can really take.
/// </remarks>
public sealed class SearchDispensableMedicationsQueryHandler(
    IAppDbContext ctx,
    IAppCurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<SearchDispensableMedicationsQuery, List<DispensableMedicationDto>>
{
    public async Task<List<DispensableMedicationDto>> Handle(
        SearchDispensableMedicationsQuery request, CancellationToken ct)
    {
        // Only pharmacy staff dispense, on their own pharmacy (403 for the administrator, who has no pharmacy).
        var pharmacyId = await currentUser.GetStockStaffPharmacyIdAsync(ct);
        var today = timeProvider.GetToday();

        // The same matching rule as the catalog search (#10): name contains the text, or ATC code starts with it.
        var namePart = request.Q.Trim().ToLower();
        var atcPrefix = MedicationRuleChecks.NormalizeAtcCode(request.Q);

        // Usable packs per medication in this pharmacy, added up ONCE with GROUP BY (only BUILT here, run below).
        var usableTotals = ctx.StockItems
            .AsNoTracking()
            .Where(s => s.PharmacyId == pharmacyId
                        && s.Quantity > 0
                        && s.Batch.ExpiryDate > today
                        && !s.Batch.IsRecalled)
            .GroupBy(s => s.Batch.MedicationId)
            .Select(g => new { MedicationId = g.Key, Quantity = g.Sum(s => s.Quantity) });

        // Query syntax for the join; Take(limit) becomes TOP(@limit), so only as many rows as the dropdown shows.
        var options =
            from m in ctx.Medications.AsNoTracking()
            join u in usableTotals on m.Id equals u.MedicationId
            where m.IsActive && (m.Name.ToLower().Contains(namePart) || m.AtcCode.StartsWith(atcPrefix))
            orderby m.Name, m.Strength, m.Id
            select new DispensableMedicationDto
            {
                Id = m.Id,
                Name = m.Name,
                Strength = m.Strength,
                AtcCode = m.AtcCode,
                IsPrescriptionOnly = m.IsPrescriptionOnly,
                AvailableQuantity = u.Quantity
            };

        return await options.Take(request.Limit).ToListAsync(ct);
    }
}
