using Market.Domain.Entities.Medications;

namespace Market.Domain.Entities.PurchaseOrders;

/// <summary>
/// Polica (#12): one line of a purchase order: "this medication, this many packs ordered, this many already received".
/// </summary>
/// <remarks>
/// Counted entity (C6 in the ER diagram): two FKs (PurchaseOrder, Medication) and two quantities.
/// In #13 every goods receipt row (GoodsReceiptItem) points to the line it delivers (PurchaseOrderItemId), and the
/// remaining quantity of a line is OrderedQuantity - ReceivedQuantity.
///
/// Design decision: a line is part of its order and is changed only through the order's methods
/// (<see cref="PurchaseOrderEntity.UpdateDraft"/>, <see cref="PurchaseOrderEntity.RegisterReceipt"/>); the quantity
/// setters are <c>internal</c>, so only code in the Domain project can call them.
///
/// Deliberately NOT a BaseEntity (no IsDeleted, no audit columns): a line removed from a DRAFT is really deleted.
/// Nothing can point to a draft line yet (goods receipts exist only for sent orders, and a sent order cannot be
/// edited), so there is no history to keep. With soft delete, removing a line from the order's collection would
/// turn into an UPDATE of a row whose required FK EF Core has just "cut", which EF rejects on SaveChanges.
/// </remarks>
public class PurchaseOrderItemEntity
{
    /// <summary>For EF Core only. Lines are created by the order (<see cref="PurchaseOrderEntity"/>).</summary>
    private PurchaseOrderItemEntity() { }

    /// <summary>Called only by PurchaseOrderEntity.SyncLines when a draft gets a new medication.</summary>
    internal PurchaseOrderItemEntity(int medicationId, int orderedQuantity)
    {
        MedicationId = medicationId;
        OrderedQuantity = orderedQuantity;
        ReceivedQuantity = 0; // issue #12: default 0; only RegisterReceipt (#13) raises it
    }

    /// <summary>Primary key (IDENTITY). Public setter: EF Core sets it after INSERT, unit tests set it by hand.</summary>
    public int Id { get; set; }

    /// <summary>FK to the order. EF Core fills it from the relationship when the order is saved.</summary>
    public int PurchaseOrderId { get; private set; }

    /// <summary>Navigation back to the order (the required end of the one-to-many relationship).</summary>
    public PurchaseOrderEntity PurchaseOrder { get; private set; } = null!;

    /// <summary>FK to the ordered medication (#10). Unique within one order (index (PurchaseOrderId, MedicationId)).</summary>
    public int MedicationId { get; private set; }

    /// <summary>Navigation to the medication, used in projections (x.Medication.Name).</summary>
    public MedicationEntity Medication { get; private set; } = null!;

    /// <summary>Ordered packs, greater than 0 (validator, entity and a CHECK constraint). Changes only in Draft.</summary>
    public int OrderedQuantity { get; internal set; }

    /// <summary>
    /// Packs already received (#13), from 0 to OrderedQuantity (CHECK constraint). Raised only by
    /// PurchaseOrderEntity.RegisterReceipt, which rejects over-delivery.
    /// </summary>
    public int ReceivedQuantity { get; internal set; }

    /// <summary>
    /// Polica (#13): SQL Server rowversion, a concurrency token. Two pharmacists receiving the same order at the same
    /// moment would both read ReceivedQuantity = 0 and both pass the over-delivery check; the second UPDATE then finds a
    /// changed RowVersion, EF Core throws DbUpdateConcurrencyException (→ 409) and nothing of that receipt is saved.
    /// </summary>
    public byte[] RowVersion { get; private set; } = [];
}
