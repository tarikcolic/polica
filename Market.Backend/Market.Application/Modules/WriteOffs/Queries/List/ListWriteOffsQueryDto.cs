namespace Market.Application.Modules.WriteOffs.Queries.List;

/// <summary>
/// Polica (#20): one row of the write-offs screen = one write-off, with what the manager needs to decide (what, how
/// many, why, the current shelf and cost) and the outcome (who decided, the loss).
/// </summary>
/// <remarks>
/// Every property except <see cref="DaysLeft"/> is read by the ONE SQL query of the page (a projection with Select).
/// </remarks>
public sealed class ListWriteOffsQueryDto
{
    public required int Id { get; init; }

    /// <summary>1 Pending, 2 Approved, 3 Rejected.</summary>
    public required WriteOffStatus Status { get; init; }

    public required int StockItemId { get; init; }
    public required int PharmacyId { get; init; }

    /// <summary>"AP-01 Apoteka Centar" (the administrator's list shows it).</summary>
    public required string PharmacyName { get; init; }

    public required string MedicationName { get; init; }
    public required string MedicationStrength { get; init; }
    public required string LotNumber { get; init; }
    public required DateOnly ExpiryDate { get; init; }

    /// <summary>Packs to write off.</summary>
    public required int Quantity { get; init; }

    /// <summary>Packs on the shelf NOW; for a Pending row the approval modal warns when it is less than Quantity.</summary>
    public required int StockQuantity { get; init; }

    public required string ReasonName { get; init; }
    public required string? Note { get; init; }

    /// <summary>UTC.</summary>
    public required DateTime RequestedAt { get; init; }
    public required string RequestedByName { get; init; }

    /// <summary>When the manager decided (approved OR rejected), UTC; null while Pending.</summary>
    public required DateTime? ApprovedAt { get; init; }
    public required string? ApprovedByName { get; init; }
    public required string? RejectionNote { get; init; }

    /// <summary>
    /// The stock item's average cost per pack NOW: for a Pending row the approval modal shows Quantity × this as the loss
    /// it is about to confirm (the cost that Approve will freeze, unless a receipt changes it in between).
    /// </summary>
    public required decimal CurrentUnitCost { get; init; }

    /// <summary>The cost frozen at approval; null while Pending or after a rejection.</summary>
    public required decimal? UnitCostSnapshot { get; init; }

    /// <summary>Quantity × UnitCostSnapshot for an approved write-off (KM); null otherwise.</summary>
    public required decimal? Loss { get; init; }

    /// <summary>Days until the batch expires today (0 = today, negative = expired); filled by the handler.</summary>
    public int DaysLeft { get; set; }
}
