namespace Market.Application.Modules.Dispensing.Queries.Preview;

/// <summary>
/// Polica (#15): the allocation preview: per requested line, the lots FEFO would take, or why it cannot be covered.
/// </summary>
public sealed class PreviewDispenseQueryDto
{
    /// <summary>true when every line is fully covered, i.e. the create command would accept the stock (the confirm
    /// button of the dialog is enabled only then).</summary>
    public required bool AllCovered { get; init; }

    /// <summary>The lines in the order of the request.</summary>
    public required List<PreviewDispenseLineDto> Lines { get; init; }
}

/// <summary>Polica (#15): the preview of one requested line.</summary>
public sealed class PreviewDispenseLineDto
{
    public required int MedicationId { get; init; }
    public required string MedicationName { get; init; }
    public required string MedicationStrength { get; init; }
    public required string AtcCode { get; init; }

    /// <summary>Rp. badge; the form uses it for the "prescription-only → type Prescription" check.</summary>
    public required bool IsPrescriptionOnly { get; init; }

    /// <summary>Packs requested.</summary>
    public required int RequestedQuantity { get; init; }

    /// <summary>All usable packs (not expired, not recalled) of this medication in the pharmacy right now.</summary>
    public required int AvailableQuantity { get; init; }

    /// <summary>true = <see cref="Allocations"/> add up to the request; false = not enough stock, no allocations.</summary>
    public required bool IsCovered { get; init; }

    /// <summary>The lots that would be used, earliest expiry first. Empty when the line is not covered.</summary>
    public required List<PreviewDispenseAllocationDto> Allocations { get; init; }
}

/// <summary>
/// Polica (#15): "take <see cref="Quantity"/> packs of lot <see cref="LotNumber"/> (expires <see cref="ExpiryDate"/>)
/// from <see cref="ShelfLocation"/>": what the pharmacist picks from the shelf.
/// </summary>
public sealed class PreviewDispenseAllocationDto
{
    public required int StockItemId { get; init; }
    public required string LotNumber { get; init; }

    /// <summary>"yyyy-MM-dd" in JSON.</summary>
    public required DateOnly ExpiryDate { get; init; }

    /// <summary>Where the packs are kept (#14), e.g. "Regal B3"; null = not set. Helps the pharmacist find the lot.</summary>
    public required string? ShelfLocation { get; init; }

    /// <summary>Packs taken from this lot.</summary>
    public required int Quantity { get; init; }
}
