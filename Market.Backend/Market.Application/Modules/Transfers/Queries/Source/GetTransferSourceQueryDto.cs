namespace Market.Application.Modules.Transfers.Queries.Source;

/// <summary>
/// Polica (#18): the batch to move, as step 1 of the transfer stepper shows it.
/// </summary>
public sealed class GetTransferSourceQueryDto
{
    public required int StockItemId { get; init; }

    /// <summary>The source pharmacy (the manager's own); step 2 leaves it out of the destination list.</summary>
    public required int PharmacyId { get; init; }

    /// <summary>"AP-01 Apoteka Centar".</summary>
    public required string PharmacyName { get; init; }

    public required string MedicationName { get; init; }
    public required string MedicationStrength { get; init; }
    public required string AtcCode { get; init; }
    public required string LotNumber { get; init; }

    /// <summary>"yyyy-MM-dd".</summary>
    public required DateOnly ExpiryDate { get; init; }

    /// <summary>Days until expiry today: 0 = today, negative = expired (then no transfer is possible).</summary>
    public required int DaysLeft { get; init; }

    /// <summary>true = the batch was recalled: no transfer is possible.</summary>
    public required bool IsRecalled { get; init; }

    /// <summary>Packs on the shelf now.</summary>
    public required int Quantity { get; init; }

    /// <summary>Packs already promised to open transfers (Requested or Approved) of this stock item.</summary>
    public required int OpenTransferQuantity { get; init; }

    /// <summary>Quantity − OpenTransferQuantity (never below 0): the maximum a new request may ask for.</summary>
    public required int AvailableQuantity { get; init; }

    /// <summary>
    /// true when a transfer can be requested now: not expired, not recalled, at least one pack available. The stepper
    /// blocks step 1 otherwise and says why (the request endpoint checks the same rules).
    /// </summary>
    public required bool CanBeMoved { get; init; }
}
