using Market.Application.Modules.Medications.Common;
using Market.Application.Modules.Settings.Common;
using Market.Application.Modules.Stock.Common;

namespace Market.Application.Modules.Stock.Queries.List;

/// <summary>
/// Polica (#14): returns one page of the stock overview (every batch on the shelves of a pharmacy), filtered and sorted,
/// with days left and the alert level of each row.
/// </summary>
/// <remarks>
/// Issue #14, "Backend": the rows are PROJECTED straight into the DTO with Select, not loaded with Include and mapped
/// afterwards. With Select, EF Core writes one SELECT that reads only the needed columns and JOINs Batches, Medications
/// and Pharmacies; nothing else is loaded and there is no extra query per row (the N+1 problem: 1 query for the page +
/// N queries for the medication of each row). FromQueryableAsync adds the COUNT(*) query for the paginator.
/// </remarks>
public sealed class ListStockQueryHandler(
    IAppDbContext ctx,
    IAppCurrentUser currentUser,
    IAppSettingsService appSettings,
    TimeProvider timeProvider)
    : IRequestHandler<ListStockQuery, PageResult<ListStockQueryDto>>
{
    public async Task<PageResult<ListStockQueryDto>> Handle(ListStockQuery request, CancellationToken ct)
    {
        // Scoping (issue #14), in the handler and not only in Angular: null = whole chain (administrator, no filter).
        var pharmacyId = await currentUser.GetVisiblePharmacyIdAsync(request.PharmacyId, ct);

        // Thresholds for the alert level (Settings, #11) and today's date in Sarajevo (TimeProvider, #5).
        var settings = await appSettings.GetAsync(ct);
        var firstThreshold = settings.ExpiryAlertFirstThresholdDays;
        var secondThreshold = settings.ExpiryAlertSecondThresholdDays;
        var today = timeProvider.GetToday();

        // Only BUILT here (IQueryable); FromQueryableAsync below runs it. AsNoTracking: read-only.
        // The global query filter (IsDeleted = 0) is applied automatically.
        var query = ctx.StockItems.AsNoTracking();

        if (pharmacyId is not null)
            query = query.Where(x => x.PharmacyId == pharmacyId);

        // Issue #14: "include zero quantity (off by default)".
        if (!request.IncludeZeroQuantity)
            query = query.Where(x => x.Quantity > 0);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim();
            var namePart = search.ToLower();
            // ATC codes and lot numbers are stored in uppercase (#10, #13), so the prefixes are normalized the same way.
            var atcPrefix = MedicationRuleChecks.NormalizeAtcCode(search);
            var lotPrefix = BatchEntity.NormalizeLotNumber(search);

            // x.Batch.Medication.Name → JOINs in the same SQL statement, not a query per row.
            query = query.Where(x =>
                x.Batch.Medication.Name.ToLower().Contains(namePart)
                || x.Batch.Medication.AtcCode.StartsWith(atcPrefix)
                || x.Batch.LotNumber.StartsWith(lotPrefix));
        }

        // "Expiry before date": inclusive, so ?expiryTo=2027-03-31 also returns the batches expiring on 31.03.2027.
        if (request.ExpiryTo is { } expiryTo)
            query = query.Where(x => x.Batch.ExpiryDate <= expiryTo);

        // "Alert level": SQL cannot call ExpiryAlertRules.GetLevel, so the level becomes the range of expiry dates it
        // covers today (GetExpiryRange, the mirror image of GetLevel), e.g. Second with 90/30 → today < expiry <= today+30.
        // A filter in SQL keeps the paging and the total count right (filtering a page in memory would not).
        if (request.AlertLevel is { } level)
        {
            var (expiresAfter, expiresOnOrBefore) =
                ExpiryAlertRules.GetExpiryRange(level, today, firstThreshold, secondThreshold);

            query = query.Where(x => x.Batch.ExpiryDate <= expiresOnOrBefore);

            if (expiresAfter is { } after)
                query = query.Where(x => x.Batch.ExpiryDate > after);
        }

        // Sorting: the chosen column first, then fixed tie-breakers (expiry, medication, lot, Id), so rows with equal
        // values keep a stable order from page to page. Value is the same expression as in the projection below.
        var sorted = (request.SortBy, request.SortDescending) switch
        {
            (StockSortBy.Medication, false) => query.OrderBy(x => x.Batch.Medication.Name).ThenBy(x => x.Batch.Medication.Strength),
            (StockSortBy.Medication, true) => query.OrderByDescending(x => x.Batch.Medication.Name).ThenByDescending(x => x.Batch.Medication.Strength),
            (StockSortBy.Quantity, false) => query.OrderBy(x => x.Quantity),
            (StockSortBy.Quantity, true) => query.OrderByDescending(x => x.Quantity),
            (StockSortBy.Value, false) => query.OrderBy(x => x.Quantity * x.AverageUnitCost),
            (StockSortBy.Value, true) => query.OrderByDescending(x => x.Quantity * x.AverageUnitCost),
            (_, true) => query.OrderByDescending(x => x.Batch.ExpiryDate),
            _ => query.OrderBy(x => x.Batch.ExpiryDate)
        };

        // Projection: SQL reads only these columns. x.Batch, x.Batch.Medication and x.Pharmacy become INNER JOINs of the
        // same statement; Quantity * AverageUnitCost is computed by SQL.
        var projected = sorted
            .ThenBy(x => x.Batch.ExpiryDate)
            .ThenBy(x => x.Batch.Medication.Name)
            .ThenBy(x => x.Batch.LotNumber)
            .ThenBy(x => x.Id)
            .Select(x => new ListStockQueryDto
            {
                Id = x.Id,
                PharmacyId = x.PharmacyId,
                PharmacyName = x.Pharmacy.Code + " " + x.Pharmacy.Name,
                MedicationId = x.Batch.MedicationId,
                MedicationName = x.Batch.Medication.Name,
                MedicationStrength = x.Batch.Medication.Strength,
                AtcCode = x.Batch.Medication.AtcCode,
                LotNumber = x.Batch.LotNumber,
                ExpiryDate = x.Batch.ExpiryDate,
                Quantity = x.Quantity,
                AverageUnitCost = x.AverageUnitCost,
                Value = x.Quantity * x.AverageUnitCost,
                ShelfLocation = x.ShelfLocation
            });

        // Two SQL queries: COUNT(*) for the total, then ONE SELECT ... OFFSET/FETCH for the rows of the requested page.
        var page = await PageResult<ListStockQueryDto>.FromQueryableAsync(projected, request.Paging, ct);

        // Days left and the alert level depend on today and on Settings, so they are computed here, in memory, by the
        // pure Domain rules, for the (at most PageSize) rows of this page. No database access in this loop.
        foreach (var row in page.Items)
        {
            row.DaysLeft = ExpiryAlertRules.DaysLeft(row.ExpiryDate, today);
            row.AlertLevel = ExpiryAlertRules.GetLevel(row.ExpiryDate, today, firstThreshold, secondThreshold);
        }

        return page;
    }
}
