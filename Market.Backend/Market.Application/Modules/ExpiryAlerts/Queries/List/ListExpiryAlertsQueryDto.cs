namespace Market.Application.Modules.ExpiryAlerts.Queries.List;

/// <summary>
/// Polica (#16): one row of the alert list = one alert, with what the pharmacist needs to find and handle the batch.
/// </summary>
/// <remarks>
/// Every property except <see cref="DaysLeft"/> is read by the ONE SQL query of the page (a projection with Select).
/// DaysLeft depends on "today", so the handler fills it in memory for the rows of this page (as in the stock overview, #14).
/// </remarks>
public sealed class ListExpiryAlertsQueryDto
{
    public required int Id { get; init; }

    /// <summary>The stock item the alert is about; the transfer (#18) and write-off (#20) actions will start from it.</summary>
    public required int StockItemId { get; init; }

    public required int PharmacyId { get; init; }

    /// <summary>"AP-01 Apoteka Centar": shown to the administrator, who sees the whole chain.</summary>
    public required string PharmacyName { get; init; }

    public required int MedicationId { get; init; }
    public required string MedicationName { get; init; }
    public required string MedicationStrength { get; init; }
    public required string AtcCode { get; init; }
    public required string LotNumber { get; init; }

    /// <summary>"yyyy-MM-dd".</summary>
    public required DateOnly ExpiryDate { get; init; }

    /// <summary>Packs on the shelf NOW (0 when the alert is resolved).</summary>
    public required int Quantity { get; init; }

    /// <summary>Where the packs are, e.g. "Regal B3" (#14); null = not set.</summary>
    public required string? ShelfLocation { get; init; }

    /// <summary>The level the alert was raised for (1 First, 2 Second, 3 Expired).</summary>
    public required ExpiryAlertLevel Level { get; init; }

    /// <summary>When the job raised it (UTC).</summary>
    public required DateTime CreatedAt { get; init; }

    /// <summary>UTC; null = not yet acknowledged.</summary>
    public required DateTime? AcknowledgedAt { get; init; }

    /// <summary>"Firstname Lastname"; null = not yet acknowledged.</summary>
    public required string? AcknowledgedByName { get; init; }

    /// <summary>0 None (open), 1 Transferred, 2 WrittenOff, 3 SoldOut.</summary>
    public required ExpiryAlertResolution Resolution { get; init; }

    /// <summary>Days until expiry today (0 = today, negative = expired); filled by the handler.</summary>
    public int DaysLeft { get; set; }
}
