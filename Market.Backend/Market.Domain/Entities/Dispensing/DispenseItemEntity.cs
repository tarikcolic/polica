using Market.Domain.Common;
using Market.Domain.Entities.Stock;

namespace Market.Domain.Entities.Dispensing;

/// <summary>
/// Polica (#15): one row of a dispense (stavka izdavanja): "2 packs from lot C2 of Paracetamol 500 mg in AP-01, at an
/// average purchase cost of 2.4500 KM per pack".
/// </summary>
/// <remarks>
/// Counted entity (C11 in the ER diagram). One row per BATCH used, not per requested medication: the pharmacist asks for
/// "5 packs of Paracetamol", the FEFO allocator takes 2 from lot C2 and 3 from lot A1, and the dispense gets two rows.
/// That is what makes every pack traceable to its lot (a batch recall, reserve R1, could find which dispenses used it).
/// It points to the <see cref="StockItem"/> (pharmacy + batch) the packs came from; the medication and lot are reached
/// through it (StockItem → Batch → Medication).
///
/// Created only by <see cref="DispenseEntity.AddItem"/> (internal factory), which also decrements the stock item, so a
/// row can never exist without its stock change. Never changed afterwards: a dispense is a fact.
/// </remarks>
public class DispenseItemEntity : BaseEntity
{
    /// <summary>For EF Core only.</summary>
    private DispenseItemEntity() { }

    /// <summary>FK to the dispense (the document header).</summary>
    public int DispenseId { get; private set; }

    /// <summary>Navigation to the dispense.</summary>
    public DispenseEntity Dispense { get; private set; } = null!;

    /// <summary>FK to the stock item (pharmacy + batch) the packs were taken from.</summary>
    public int StockItemId { get; private set; }

    /// <summary>Navigation to the stock item (→ Batch → lot number, expiry date, medication).</summary>
    public StockItemEntity StockItem { get; private set; } = null!;

    /// <summary>Packs taken from this batch, more than 0 (CHECK constraint).</summary>
    public int Quantity { get; private set; }

    /// <summary>
    /// The stock item's AverageUnitCost (KM per pack, decimal(18,4)) AT THE MOMENT of dispensing.
    /// </summary>
    /// <remarks>
    /// A copy ("snapshot"), not a lookup: the average of the stock item changes with every later receipt (#13) or
    /// transfer-in (#19), but the cost of THESE packs is what they were worth when they left the shelf. Reports on the
    /// cost of dispensed goods (dashboard, #21) read this column, so they never change after the fact.
    /// </remarks>
    public decimal UnitCostSnapshot { get; private set; }

    /// <summary>
    /// Creates a row. Internal: only <see cref="DispenseEntity.AddItem"/> (same project) calls it, after the stock item
    /// has accepted the decrement. The dispense is new (Id 0); EF Core fills DispenseId when it saves the dispense with
    /// its Items.
    /// </summary>
    internal static DispenseItemEntity Create(StockItemEntity stockItem, int quantity, decimal unitCostSnapshot) => new()
    {
        StockItem = stockItem,
        StockItemId = stockItem.Id,
        Quantity = quantity,
        UnitCostSnapshot = unitCostSnapshot
    };
}
