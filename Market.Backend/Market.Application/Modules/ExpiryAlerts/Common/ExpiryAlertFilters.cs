namespace Market.Application.Modules.ExpiryAlerts.Common;

/// <summary>
/// Polica (#16): the WHERE conditions of expiry alerts, written once and shared by the alert list and the header badge
/// count, so "the badge count matches the unacknowledged alerts in the list" (acceptance criterion) holds by
/// construction: both run exactly the same conditions.
/// </summary>
/// <remarks>
/// Extension methods on IQueryable: they only ADD a Where to the query (nothing runs until the handler calls
/// ToListAsync / CountAsync), so EF Core still turns the whole chain into one SQL statement.
/// </remarks>
public static class ExpiryAlertFilters
{
    /// <summary>
    /// Only the alerts of one pharmacy (through the stock item); null = the whole chain (administrator without a filter).
    /// The pharmacy comes from StockAccess.GetVisiblePharmacyIdAsync, never straight from the URL.
    /// </summary>
    public static IQueryable<ExpiryAlertEntity> InPharmacy(this IQueryable<ExpiryAlertEntity> query, int? pharmacyId) =>
        pharmacyId is null ? query : query.Where(x => x.StockItem.PharmacyId == pharmacyId);

    /// <summary>Nobody has acknowledged it yet (AcknowledgedAt IS NULL).</summary>
    public static IQueryable<ExpiryAlertEntity> Unacknowledged(this IQueryable<ExpiryAlertEntity> query) =>
        query.Where(x => x.AcknowledgedAt == null);

    /// <summary>
    /// Still open: the stock item has not been emptied by a dispense, transfer or write-off (Resolution = None).
    /// </summary>
    public static IQueryable<ExpiryAlertEntity> Open(this IQueryable<ExpiryAlertEntity> query) =>
        query.Where(x => x.Resolution == ExpiryAlertResolution.None);

    /// <summary>
    /// "Needs attention" = unacknowledged AND open: what the header badge counts (decision for #16: an alert of a batch
    /// that has already sold out needs nobody's attention). The list's default view applies the same two filters.
    /// </summary>
    public static IQueryable<ExpiryAlertEntity> NeedingAttention(this IQueryable<ExpiryAlertEntity> query) =>
        query.Unacknowledged().Open();
}
