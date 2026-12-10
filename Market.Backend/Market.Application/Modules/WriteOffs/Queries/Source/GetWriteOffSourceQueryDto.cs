namespace Market.Application.Modules.WriteOffs.Queries.Source;

/// <summary>
/// Polica (#20): the header of the propose dialog: which batch, where, how many packs are on the shelf and how many are
/// already proposed in other pending write-offs.
/// </summary>
public sealed class GetWriteOffSourceQueryDto
{
    public required int StockItemId { get; init; }
    public required int PharmacyId { get; init; }

    /// <summary>"AP-01 Apoteka Centar".</summary>
    public required string PharmacyName { get; init; }

    public required string MedicationName { get; init; }
    public required string MedicationStrength { get; init; }
    public required string LotNumber { get; init; }

    /// <summary>"yyyy-MM-dd".</summary>
    public required DateOnly ExpiryDate { get; init; }

    /// <summary>Days until the batch expires today (0 = today, negative = expired: the usual write-off case).</summary>
    public required int DaysLeft { get; init; }

    public required bool IsRecalled { get; init; }

    /// <summary>Packs on the shelf.</summary>
    public required int Quantity { get; init; }

    /// <summary>Packs already proposed in other Pending write-offs of this stock item.</summary>
    public required int PendingWriteOffQuantity { get; init; }

    /// <summary>Quantity − PendingWriteOffQuantity, never below 0: the maximum of the quantity field.</summary>
    public required int AvailableQuantity { get; init; }

    /// <summary>
    /// Current average cost per pack (KM). Only an estimate of the loss: the real loss is valued with the cost at the
    /// moment of approval (WriteOffEntity.Approve).
    /// </summary>
    public required decimal AverageUnitCost { get; init; }
}
