namespace Market.Application.Modules.Transfers.Queries.List;

/// <summary>
/// Polica (#18): one row of the transfers screen = one transfer, with what both pharmacies need to act on it: what, how
/// many, from where to where, why, and who did what when (requested, decided, and since #19 shipped and received). A DTO, so the API never returns the entity itself.
/// </summary>
/// <remarks>
/// Every property except <see cref="DaysLeft"/> is read by the ONE SQL query of the page (a projection with Select).
/// DaysLeft depends on "today", so the handler fills it in memory for the rows of this page (as in the alert list, #16).
/// </remarks>
public sealed class ListStockTransfersQueryDto
{
    public required int Id { get; init; }

    /// <summary>1 Requested … 6 Cancelled; the screen shows it as a coloured badge and picks the actions from it.</summary>
    public required StockTransferStatus Status { get; init; }

    /// <summary>The source stock item (batch in the source pharmacy).</summary>
    public required int StockItemId { get; init; }

    public required int FromPharmacyId { get; init; }

    /// <summary>"AP-01 Apoteka Centar".</summary>
    public required string FromPharmacyName { get; init; }

    public required int ToPharmacyId { get; init; }

    /// <summary>"AP-03 Apoteka Grbavica".</summary>
    public required string ToPharmacyName { get; init; }

    public required string MedicationName { get; init; }
    public required string MedicationStrength { get; init; }
    public required string LotNumber { get; init; }

    /// <summary>"yyyy-MM-dd".</summary>
    public required DateOnly ExpiryDate { get; init; }

    /// <summary>Packs to move.</summary>
    public required int Quantity { get; init; }

    public required string Reason { get; init; }

    /// <summary>UTC.</summary>
    public required DateTime RequestedAt { get; init; }

    /// <summary>"Firstname Lastname" of the source manager.</summary>
    public required string RequestedByName { get; init; }

    /// <summary>When the destination decided (approved OR rejected), UTC; null = no decision yet.</summary>
    public required DateTime? ApprovedAt { get; init; }

    /// <summary>Who decided (approved OR rejected); null = no decision yet.</summary>
    public required string? ApprovedByName { get; init; }

    /// <summary>The destination's reason for a rejection; null otherwise.</summary>
    public required string? RejectionNote { get; init; }

    /// <summary>Polica (#19): when the packs left the source, UTC; null until shipped. Shipped + no ReceivedAt = in transit.</summary>
    public required DateTime? ShippedAt { get; init; }

    /// <summary>Polica (#19): who shipped them (a manager or pharmacist of the source); null until shipped.</summary>
    public required string? ShippedByName { get; init; }

    /// <summary>Polica (#19): when the packs arrived in the destination, UTC; null until received.</summary>
    public required DateTime? ReceivedAt { get; init; }

    /// <summary>Polica (#19): who received them (a manager or pharmacist of the destination); null until received.</summary>
    public required string? ReceivedByName { get; init; }

    /// <summary>Days until the batch expires today (0 = today, negative = expired); filled by the handler.</summary>
    public int DaysLeft { get; set; }
}
