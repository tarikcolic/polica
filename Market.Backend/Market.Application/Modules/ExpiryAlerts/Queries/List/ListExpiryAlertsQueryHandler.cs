using Market.Application.Modules.ExpiryAlerts.Common;
using Market.Application.Modules.Medications.Common;
using Market.Application.Modules.Stock.Common;

namespace Market.Application.Modules.ExpiryAlerts.Queries.List;

/// <summary>
/// Polica (#16): one page of expiry alerts (issue #16, "Alert list"): scoped to the user's pharmacy (administrator: all,
/// with a pharmacy filter), filtered by level, acknowledged and medication, sorted by expiry ascending.
/// </summary>
/// <remarks>
/// Projected straight into the DTO with Select: alert → stock item → batch → medication, and the pharmacy and the
/// acknowledging user, become JOINs of one SQL statement (no Include, no query per row). FromQueryableAsync adds the
/// COUNT(*) for the paginator. The pharmacy / acknowledged / open conditions are the shared ExpiryAlertFilters, the same
/// ones the header badge count uses.
/// </remarks>
public sealed class ListExpiryAlertsQueryHandler(
    IAppDbContext ctx,
    IAppCurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<ListExpiryAlertsQuery, PageResult<ListExpiryAlertsQueryDto>>
{
    public async Task<PageResult<ListExpiryAlertsQueryDto>> Handle(ListExpiryAlertsQuery request, CancellationToken ct)
    {
        // Scoping (#8, #14): administrator → the chosen pharmacy or the whole chain (null); manager or pharmacist → ALWAYS
        // their own pharmacy, whatever pharmacyId the URL carries.
        var pharmacyId = await currentUser.GetVisiblePharmacyIdAsync(request.PharmacyId, ct);

        // Only BUILT here; FromQueryableAsync below runs it. AsNoTracking: read-only.
        var query = ctx.ExpiryAlerts.AsNoTracking().InPharmacy(pharmacyId);

        if (!request.IncludeResolved)
            query = query.Open();

        if (request.Acknowledged is true)
            query = query.Where(x => x.AcknowledgedAt != null);
        else if (request.Acknowledged is false)
            query = query.Unacknowledged();

        if (request.Level is not null)
            query = query.Where(x => x.Level == request.Level);

        // The same search rule as the stock overview (#14): name contains, ATC code or lot number starts with the text.
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim();
            var namePart = search.ToLower();
            var atcPrefix = MedicationRuleChecks.NormalizeAtcCode(search);
            var lotPrefix = BatchEntity.NormalizeLotNumber(search);

            query = query.Where(x =>
                x.StockItem.Batch.Medication.Name.ToLower().Contains(namePart)
                || x.StockItem.Batch.Medication.AtcCode.StartsWith(atcPrefix)
                || x.StockItem.Batch.LotNumber.StartsWith(lotPrefix));
        }

        // Issue #16: "sorted by expiry ascending": the batch that expires first is the most urgent one. For the same
        // batch the higher level (the newer, more urgent alert) comes first; Id keeps the order stable between pages.
        var projected = query
            .OrderBy(x => x.StockItem.Batch.ExpiryDate)
            .ThenByDescending(x => x.Level)
            .ThenBy(x => x.Id)
            .Select(x => new ListExpiryAlertsQueryDto
            {
                Id = x.Id,
                StockItemId = x.StockItemId,
                PharmacyId = x.StockItem.PharmacyId,
                PharmacyName = x.StockItem.Pharmacy.Code + " " + x.StockItem.Pharmacy.Name,
                MedicationId = x.StockItem.Batch.MedicationId,
                MedicationName = x.StockItem.Batch.Medication.Name,
                MedicationStrength = x.StockItem.Batch.Medication.Strength,
                AtcCode = x.StockItem.Batch.Medication.AtcCode,
                LotNumber = x.StockItem.Batch.LotNumber,
                ExpiryDate = x.StockItem.Batch.ExpiryDate,
                Quantity = x.StockItem.Quantity,
                ShelfLocation = x.StockItem.ShelfLocation,
                Level = x.Level,
                CreatedAt = x.CreatedAt,
                AcknowledgedAt = x.AcknowledgedAt,
                // LEFT JOIN to Users: null while nobody has acknowledged it.
                AcknowledgedByName = x.AcknowledgedBy == null
                    ? null
                    : x.AcknowledgedBy.Firstname + " " + x.AcknowledgedBy.Lastname,
                Resolution = x.Resolution
            });

        var page = await PageResult<ListExpiryAlertsQueryDto>.FromQueryableAsync(projected, request.Paging, ct);

        // Days left for the rows of this page only, with the same pure function as the stock overview (#14).
        var today = timeProvider.GetToday();
        foreach (var row in page.Items)
            row.DaysLeft = ExpiryAlertRules.DaysLeft(row.ExpiryDate, today);

        return page;
    }
}
