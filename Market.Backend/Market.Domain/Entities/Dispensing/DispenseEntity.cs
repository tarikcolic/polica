using System.Globalization;
using Market.Domain.Common;
using Market.Domain.Entities.Identity;
using Market.Domain.Entities.Pharmacies;
using Market.Domain.Entities.Stock;

namespace Market.Domain.Entities.Dispensing;

/// <summary>
/// Polica (#15): a dispense (izdavanje): the document of one sale to a patient, e.g. "DSP-2026-00017, on prescription
/// RP-55821, AP-01, Amra, 09.12.2026. 10:42, 2 medications". Step 3 of the main flow (#3).
/// </summary>
/// <remarks>
/// Counted entity (C10 in the ER diagram), with its rows <see cref="DispenseItemEntity"/> (C11), one per batch used.
///
/// Built like PurchaseOrderEntity (#12): private setters, a private constructor for EF Core, and methods for every change,
/// so the rules below live in one place and a handler cannot skip them:
/// <list type="bullet">
/// <item><see cref="Create"/>: the header; "type Prescription → prescription number required";</item>
/// <item><see cref="AddItem"/>: one row per FEFO allocation; it decrements the stock item in the same step and copies
/// its average cost.</item>
/// </list>
/// The rules that need the database (the medication exists and is active, a prescription-only medication needs type
/// Prescription, enough stock) are checked by CreateDispenseCommandHandler BEFORE this entity is created, with field
/// errors per line (400). A dispense is never changed or deleted after it is saved (no endpoint for that).
/// </remarks>
public class DispenseEntity : BaseEntity
{
    /// <summary>
    /// The rows. A private List only this class changes; outside code sees it read-only through <see cref="Items"/>.
    /// EF Core finds the field by name (_items for Items) and fills it when loading with Include(x => x.Items).
    /// </summary>
    private readonly List<DispenseItemEntity> _items = new();

    /// <summary>For EF Core only. Code creates dispenses with <see cref="Create"/>.</summary>
    private DispenseEntity() { }

    /// <summary>
    /// Business number, e.g. "DSP-2026-00017" (<see cref="FormatNumber"/>), from the SQL Server SEQUENCE
    /// DispenseNumbers (IDispenseNumberGenerator), like the purchase order numbers of #12. Unique index.
    /// </summary>
    public string Number { get; private set; } = string.Empty;

    /// <summary>Prescription or over the counter.</summary>
    public DispenseType Type { get; private set; }

    /// <summary>
    /// Number of the doctor's prescription (recept), e.g. "RP-55821". Required for <see cref="DispenseType.Prescription"/>,
    /// always null for <see cref="DispenseType.OverTheCounter"/>. Max 50. Stored trimmed.
    /// </summary>
    public string? PrescriptionNumber { get; private set; }

    /// <summary>When the medication was handed over, UTC (datetime2). The history filters by it (Sarajevo days).</summary>
    public DateTime DispensedAt { get; private set; }

    /// <summary>
    /// FK to the pharmacy that dispensed: the user's own pharmacy, read from the database (never from the request).
    /// Every stock item of the rows belongs to this pharmacy (<see cref="AddItem"/> checks it).
    /// </summary>
    public int PharmacyId { get; private set; }

    /// <summary>Navigation to the pharmacy, used in projections (x.Pharmacy.Name).</summary>
    public PharmacyEntity Pharmacy { get; private set; } = null!;

    /// <summary>
    /// FK to the user who dispensed: a pharmacist or the pharmacy's manager (both may dispense, issue #15). Named
    /// "Pharmacist" as in the ER diagram, because that is the usual role at the counter.
    /// </summary>
    public int PharmacistId { get; private set; }

    /// <summary>Navigation to that user, for the "Izdao" column (first and last name).</summary>
    public MarketUserEntity Pharmacist { get; private set; } = null!;

    /// <summary>The rows, read-only from outside. Added only through <see cref="AddItem"/>.</summary>
    public IReadOnlyCollection<DispenseItemEntity> Items => _items;

    /// <summary>
    /// Creates the header of a dispense (without rows; the handler then calls <see cref="AddItem"/> per allocation).
    /// </summary>
    /// <param name="number">From <see cref="FormatNumber"/> with the next value of the sequence.</param>
    /// <param name="type">Prescription or over the counter.</param>
    /// <param name="prescriptionNumber">Required for a prescription; ignored (stored as null) over the counter.</param>
    /// <param name="pharmacyId">The user's own pharmacy.</param>
    /// <param name="pharmacistId">The user who dispenses.</param>
    /// <param name="dispensedAtUtc">The current UTC time (TimeProvider in the handler; the Domain has no clock).</param>
    /// <exception cref="MarketDomainException">Unknown type, or a prescription without a prescription number.</exception>
    public static DispenseEntity Create(
        string number,
        DispenseType type,
        string? prescriptionNumber,
        int pharmacyId,
        int pharmacistId,
        DateTime dispensedAtUtc)
    {
        // Enum.IsDefined: JSON could carry any int (e.g. 7); the validator rejects it first, this is the last guard.
        if (!Enum.IsDefined(type))
            throw new MarketDomainException("Nepoznata vrsta izdavanja.");

        var trimmed = string.IsNullOrWhiteSpace(prescriptionNumber) ? null : prescriptionNumber.Trim();

        // Issue #15: "Type Prescription → PrescriptionNumber required". The validator gives the readable field error
        // first; the database has the same rule as a CHECK constraint (DispenseEntityConfiguration).
        if (type == DispenseType.Prescription && trimmed is null)
            throw new MarketDomainException("Broj recepta je obavezan za izdavanje na recept.");

        return new DispenseEntity
        {
            Number = number,
            Type = type,
            // Over the counter there is no prescription: a number typed by mistake is not stored, so the column means
            // exactly one thing ("the prescription this dispense was made on").
            PrescriptionNumber = type == DispenseType.Prescription ? trimmed : null,
            PharmacyId = pharmacyId,
            PharmacistId = pharmacistId,
            DispensedAt = dispensedAtUtc
        };
    }

    /// <summary>
    /// Adds one row: <paramref name="quantity"/> packs taken from <paramref name="stockItem"/>. Called once per
    /// FefoAllocation. Decrements the stock item (StockItemEntity.Dispense) and copies its current AverageUnitCost into
    /// <see cref="DispenseItemEntity.UnitCostSnapshot"/>.
    /// </summary>
    /// <returns>The new row; the handler creates its StockMovement (StockMovementEntity.ForDispense) from it.</returns>
    /// <exception cref="MarketDomainException">
    /// The stock item belongs to another pharmacy, or it does not have that many packs (StockItemEntity.Dispense).
    /// </exception>
    public DispenseItemEntity AddItem(StockItemEntity stockItem, int quantity)
    {
        // A pharmacy dispenses only from its OWN shelves. The handler loads only this pharmacy's stock, so this never
        // fails in normal use; it is the entity's guard against a wrong caller.
        if (stockItem.PharmacyId != PharmacyId)
            throw new MarketDomainException("Serija nije na zalihi apoteke koja izdaje.");

        // Order matters: the decrement runs first and throws if there are not enough packs; only then is the row
        // created and added, so a failed call leaves both the dispense and the stock item unchanged.
        // The average cost is the same before and after the decrement (dispensing does not change it), so the
        // snapshot is the cost of exactly these packs.
        stockItem.Dispense(quantity);

        var item = DispenseItemEntity.Create(stockItem, quantity, stockItem.AverageUnitCost);
        _items.Add(item);
        return item;
    }

    /// <summary>
    /// The number format, like the purchase orders' "PO-…" (#12): "DSP-{yyyy}-{00000}", e.g. FormatNumber(2026, 17) =
    /// "DSP-2026-00017". DSP = DiSPense. D5 pads to 5 digits; the sequence does not restart every year, so the counting
    /// part keeps growing across years and the number stays unique.
    /// </summary>
    public static string FormatNumber(int year, int sequenceValue) =>
        $"DSP-{year}-{sequenceValue.ToString("D5", CultureInfo.InvariantCulture)}";

    /// <summary>
    /// Single source of truth for the limits, used by the EF configuration (column sizes) and the validators; the
    /// Angular form has the same numbers (dispense-constraints.ts).
    /// </summary>
    public static class Constraints
    {
        /// <summary>"DSP-2026-00017" is 14 characters; 20 leaves room for a 6-7 digit counter.</summary>
        public const int NumberMaxLength = 20;

        public const int PrescriptionNumberMaxLength = 50;

        /// <summary>Upper limit of requested lines (medications) in one dispense; a real one has a few.</summary>
        public const int MaxLines = 50;

        /// <summary>Upper limit of packs in one line: catches a typo such as 100 instead of 1 at the counter.</summary>
        public const int QuantityMax = 1_000;
    }
}
