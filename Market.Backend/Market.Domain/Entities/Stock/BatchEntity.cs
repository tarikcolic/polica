using Market.Domain.Common;
using Market.Domain.Entities.Medications;

namespace Market.Domain.Entities.Stock;

/// <summary>
/// Polica (#13): a batch (serija, "lot") of a medication: the packs one manufacturer produced together, with ONE lot
/// number and ONE expiry date printed on every box, e.g. "Paracetamol 500 mg, lot A123, expires 31.03.2028.".
/// </summary>
/// <remarks>
/// Counted entity (C7 in the ER diagram). A batch belongs to the whole chain, not to one pharmacy: the same lot can be
/// on the shelves of several pharmacies; how many packs each one has is in <see cref="StockItemEntity"/>
/// (one row per pharmacy and batch). Expiry is a property of the batch, which is why FEFO (#15), the expiry alerts (#16)
/// and transfers (#18) all work on batches.
///
/// Created the first time a lot arrives (goods receipt, #13); a later receipt of the same lot (same medication and lot
/// number) reuses this row, and its dates must then match the stored ones.
/// Changed only through <see cref="Create"/> (private setters), so the date rule cannot be skipped.
/// </remarks>
public class BatchEntity : BaseEntity
{
    /// <summary>For EF Core only. Code creates batches with <see cref="Create"/>.</summary>
    private BatchEntity() { }

    /// <summary>FK to the medication (#10). Unique together with <see cref="LotNumber"/>.</summary>
    public int MedicationId { get; private set; }

    /// <summary>Navigation to the medication, used in projections (x.Medication.Name).</summary>
    public MedicationEntity Medication { get; private set; } = null!;

    /// <summary>
    /// Lot number as printed on the box, e.g. "A123". Stored trimmed and in UPPERCASE (<see cref="NormalizeLotNumber"/>),
    /// so "a123 " typed by a pharmacist finds the stored "A123". Max 50.
    /// </summary>
    public string LotNumber { get; private set; } = string.Empty;

    /// <summary>Production day (DateOnly → SQL date). Not after the day of the first receipt.</summary>
    public DateOnly ManufactureDate { get; private set; }

    /// <summary>Expiry day (DateOnly → SQL date). After the manufacture day. FEFO (#15) sorts by it.</summary>
    public DateOnly ExpiryDate { get; private set; }

    /// <summary>
    /// true = the batch was recalled (povučena) by the manufacturer or the agency: it may not be received, dispensed or
    /// transferred. Always false in #13; set by the reserve functionality R1 (batch recall) if it is ever built.
    /// </summary>
    public bool IsRecalled { get; private set; }

    /// <summary>
    /// Creates a new batch. Called by the goods receipt handler when a lot arrives for the first time.
    /// </summary>
    /// <exception cref="MarketDomainException">The lot number is empty or the expiry is not after the manufacture day.</exception>
    public static BatchEntity Create(int medicationId, string lotNumber, DateOnly manufactureDate, DateOnly expiryDate)
    {
        var lot = NormalizeLotNumber(lotNumber);
        if (lot.Length == 0)
            throw new MarketDomainException("Broj serije je obavezan.");

        // Issue #13: ExpiryDate > ManufactureDate. The validator gives the readable field error first; this is the
        // entity's own last guard, so no code path can store a batch that expires before it was made.
        if (expiryDate <= manufactureDate)
            throw new MarketDomainException("Rok trajanja mora biti nakon datuma proizvodnje.");

        return new BatchEntity
        {
            MedicationId = medicationId,
            LotNumber = lot,
            ManufactureDate = manufactureDate,
            ExpiryDate = expiryDate,
            IsRecalled = false
        };
    }

    /// <summary>
    /// The form in which lot numbers are stored and compared: trimmed and uppercase ("a123 " → "A123").
    /// One method for it, used by the entity and by the handler that looks for an existing batch.
    /// </summary>
    public static string NormalizeLotNumber(string lotNumber) => lotNumber.Trim().ToUpperInvariant();

    /// <summary>Limits shared by the EF configuration and the validators.</summary>
    public static class Constraints
    {
        public const int LotNumberMaxLength = 50;
    }
}
