using Market.Application.Modules.Stock.Common;

namespace Market.Application.Modules.Dispensing.Queries.List;

/// <summary>
/// Polica (#15): returns one page of the dispense history (issue #15: "paged history with date range"), newest first,
/// filtered by date range, type and (administrator only) pharmacy.
/// </summary>
/// <remarks>
/// Projected straight into the DTO with Select (no Include + mapping): x.Pharmacy and x.Pharmacist become JOINs, and the
/// medication count and pack total become subqueries in the same SQL statement, so there is no query per row (N+1).
/// The filters (PharmacyId, DispensedAt) match the index (PharmacyId, DispensedAt) of DispenseEntityConfiguration.
/// </remarks>
public sealed class ListDispensesQueryHandler(IAppDbContext ctx, IAppCurrentUser currentUser, TimeProvider timeProvider)
    : IRequestHandler<ListDispensesQuery, PageResult<ListDispensesQueryDto>>
{
    public async Task<PageResult<ListDispensesQueryDto>> Handle(ListDispensesQuery request, CancellationToken ct)
    {
        // Scoping (#8, #14): administrator → the chosen pharmacy or the whole chain (null); a manager or pharmacist →
        // ALWAYS their own pharmacy, whatever pharmacyId the URL carries. In the handler, not only in Angular.
        var pharmacyId = await currentUser.GetVisiblePharmacyIdAsync(request.PharmacyId, ct);

        // Only BUILT here (IQueryable); FromQueryableAsync below runs it. AsNoTracking: read-only.
        var query = ctx.Dispenses.AsNoTracking();

        if (pharmacyId is not null)
            query = query.Where(x => x.PharmacyId == pharmacyId);

        if (request.Type is not null)
            query = query.Where(x => x.Type == request.Type);

        // The filter days are Sarajevo days; DispensedAt is UTC. ToUtcStartOfDay converts the start of a day to UTC, and
        // an inclusive "to" day becomes "before the start of the next day" (DateTimeExtensions, #12).
        if (request.DispensedFrom is { } from)
        {
            var fromUtc = timeProvider.ToUtcStartOfDay(from);
            query = query.Where(x => x.DispensedAt >= fromUtc);
        }

        if (request.DispensedTo is { } to)
        {
            var beforeUtc = timeProvider.ToUtcStartOfDay(to.AddDays(1));
            query = query.Where(x => x.DispensedAt < beforeUtc);
        }

        // Newest first; ThenBy(Id) keeps the order stable between pages when two rows have the same timestamp.
        var projected = query
            .OrderByDescending(x => x.DispensedAt)
            .ThenByDescending(x => x.Id)
            .Select(x => new ListDispensesQueryDto
            {
                Id = x.Id,
                Number = x.Number,
                Type = x.Type,
                PrescriptionNumber = x.PrescriptionNumber,
                DispensedAt = x.DispensedAt,
                PharmacyName = x.Pharmacy.Code + " " + x.Pharmacy.Name,
                PharmacistName = x.Pharmacist.Firstname + " " + x.Pharmacist.Lastname,
                // Row → stock item → batch → medication; Distinct().Count() = COUNT(DISTINCT MedicationId).
                MedicationCount = x.Items.Select(i => i.StockItem.Batch.MedicationId).Distinct().Count(),
                TotalQuantity = x.Items.Sum(i => i.Quantity)
            });

        // Two SQL queries: COUNT(*) for the total, then OFFSET/FETCH for the requested page.
        return await PageResult<ListDispensesQueryDto>.FromQueryableAsync(projected, request.Paging, ct);
    }
}
