namespace Market.Domain.Entities.Stock;

/// <summary>
/// Polica (#14, defined by #16): how close a batch is to its expiry date, measured against the two thresholds from
/// Settings (#11). A batch further away than the first threshold has NO level (null), i.e. no warning.
/// </summary>
/// <remarks>
/// The names are First / Second / Expired on purpose, NOT "Days90" / "Days30": the day counts come from Settings, so a
/// level called "Days90" would be wrong the moment the administrator changes the first threshold to 120 (issue #16).
/// The numbers grow with the urgency (1 → 3), so "more urgent" is simply a bigger value.
/// Used by the stock overview (#14: badge colour and the "alert level" filter) and later by the daily expiry alerts
/// (#16: the ExpiryAlert entity stores one of these values). The calculation is in <see cref="ExpiryAlertRules"/>.
/// Sent over JSON as a number (1, 2, 3), like PurchaseOrderStatus: the API has no JsonStringEnumConverter. The explicit
/// values keep the numbers stable; the Angular enum (stock-api.model.ts) uses the same numbers.
/// </remarks>
public enum ExpiryAlertLevel
{
    /// <summary>First warning: days left ≤ the first threshold (default 90) and more than the second one.</summary>
    First = 1,

    /// <summary>Second, urgent warning: days left ≤ the second threshold (default 30) and more than 0.</summary>
    Second = 2,

    /// <summary>Expired: days left ≤ 0, i.e. the expiry day is today or already past.</summary>
    Expired = 3
}
