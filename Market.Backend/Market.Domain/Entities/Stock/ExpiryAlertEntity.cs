using Market.Domain.Common;
using Market.Domain.Entities.Identity;

namespace Market.Domain.Entities.Stock;

/// <summary>
/// Polica (#16): an expiry alert (upozorenje o roku): "lot A123 of Paracetamol in AP-01 has reached the Second threshold
/// (30 days or less left)". Raised by the expiry alert job, shown in the pharmacy's alert list and header badge.
/// </summary>
/// <remarks>
/// Counted entity (C12 in the ER diagram). One alert per stock item (= one batch in one pharmacy) and LEVEL: unique
/// (StockItemId, Level). That index is what makes the job idempotent: a batch crossing the 90-day threshold gets ONE
/// First alert, however many times the job runs; when it crosses 30 days it gets a second alert (Second), and at 0 days
/// a third (Expired). Older alerts are never deleted or changed by the job, not even when the administrator changes the
/// thresholds (acceptance criterion of #16).
///
/// Life cycle, every step a method (private setters, like PurchaseOrderEntity in #12):
/// <code>
/// Raise()        → open, unacknowledged         (the job)
/// Acknowledge()  → a pharmacist / manager has seen it (AcknowledgedAt, AcknowledgedById)
/// Resolve(...)   → the stock item reached 0 by dispensing (#15), transfer (#19) or write-off (#20)
/// </code>
/// Acknowledge and Resolve are independent: an alert can be resolved before anyone acknowledged it, and the other way
/// round. The header badge counts alerts that are unacknowledged AND still open (Resolution None).
/// </remarks>
public class ExpiryAlertEntity : BaseEntity
{
    /// <summary>For EF Core only. The job creates alerts with <see cref="Raise"/>.</summary>
    private ExpiryAlertEntity() { }

    /// <summary>FK to the stock item (pharmacy + batch) the alert is about. Part of the unique (StockItemId, Level).</summary>
    public int StockItemId { get; private set; }

    /// <summary>Navigation to the stock item (→ pharmacy, → batch → lot, expiry, medication).</summary>
    public StockItemEntity StockItem { get; private set; } = null!;

    /// <summary>
    /// The threshold that was reached when the alert was raised: First, Second or Expired (ExpiryAlertRules.GetLevel with
    /// the thresholds from Settings at that moment). Never changes; a later level is a NEW alert.
    /// </summary>
    public ExpiryAlertLevel Level { get; private set; }

    /// <summary>
    /// When the job raised the alert, UTC. A business timestamp shown in the list, as in the ER diagram; the BaseEntity
    /// audit column CreatedAtUtc is the technical "row inserted" time (the same moment here, but a different meaning,
    /// like Dispense.DispensedAt or GoodsReceiptItem.ReceivedAt).
    /// </summary>
    public DateTime CreatedAt { get; private set; }

    /// <summary>When a pharmacist or manager acknowledged it, UTC; null = not yet.</summary>
    public DateTime? AcknowledgedAt { get; private set; }

    /// <summary>FK to the user who acknowledged it; null = not yet.</summary>
    public int? AcknowledgedById { get; private set; }

    /// <summary>Navigation to that user, for the "Potvrdio/la" column.</summary>
    public MarketUserEntity? AcknowledgedBy { get; private set; }

    /// <summary>None while the packs are on the shelf; set once by <see cref="Resolve"/> when the stock item reaches 0.</summary>
    public ExpiryAlertResolution Resolution { get; private set; }

    /// <summary>
    /// A new, open, unacknowledged alert. Called by the expiry alert job (RaiseExpiryAlertsCommandHandler) only for a level
    /// the stock item has no alert for yet (ExpiryAlertRules.LevelToRaise); the unique index guards the rest.
    /// </summary>
    /// <param name="stockItemId">The stock item (it exists; the job reads it from the database).</param>
    /// <param name="level">The level reached now.</param>
    /// <param name="createdAtUtc">The run's time (TimeProvider in the handler; the Domain has no clock).</param>
    /// <exception cref="MarketDomainException">Unknown level.</exception>
    public static ExpiryAlertEntity Raise(int stockItemId, ExpiryAlertLevel level, DateTime createdAtUtc)
    {
        if (!Enum.IsDefined(level))
            throw new MarketDomainException("Nepoznat nivo upozorenja.");

        return new ExpiryAlertEntity
        {
            StockItemId = stockItemId,
            Level = level,
            CreatedAt = createdAtUtc,
            Resolution = ExpiryAlertResolution.None
        };
    }

    /// <summary>
    /// "Seen": a pharmacist or manager of the pharmacy confirms they know about the batch (the "Potvrdi" button). The
    /// alert then leaves the header badge; the batch itself is handled by a transfer (#18/#19) or a write-off (#20).
    /// </summary>
    /// <exception cref="MarketDomainException">Already acknowledged (409; someone else clicked first).</exception>
    public void Acknowledge(int userId, DateTime acknowledgedAtUtc)
    {
        if (AcknowledgedAt is not null)
            throw new MarketDomainException("Upozorenje je već potvrđeno.");

        AcknowledgedAt = acknowledgedAtUtc;
        AcknowledgedById = userId;
    }

    /// <summary>
    /// Closes the alert because the stock item reached 0 by the given route (#15 dispense, #19 transfer, #20 write-off).
    /// Set once: the first route that empties the shelf is the answer.
    /// </summary>
    /// <exception cref="MarketDomainException">None passed, or the alert is already resolved.</exception>
    public void Resolve(ExpiryAlertResolution resolution)
    {
        if (resolution == ExpiryAlertResolution.None || !Enum.IsDefined(resolution))
            throw new MarketDomainException("Neispravan ishod upozorenja.");

        if (Resolution != ExpiryAlertResolution.None)
            throw new MarketDomainException("Upozorenje je već zatvoreno.");

        Resolution = resolution;
    }
}
