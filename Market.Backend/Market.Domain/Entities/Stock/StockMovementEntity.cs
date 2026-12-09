using Market.Domain.Common;
using Market.Domain.Entities.Dispensing;
using Market.Domain.Entities.Identity;
using Market.Domain.Entities.PurchaseOrders;

namespace Market.Domain.Entities.Stock;

/// <summary>
/// Polica (#13): one line of the stock log (dnevnik promjena zalihe): "+20 packs of lot A123 in AP-01, receipt,
/// 08.12.2026. 10:15, Amra". Every change of StockItem.Quantity writes one, in the SAME SaveChangesAsync, so the log and
/// the quantity can never disagree (the sum of QuantityChange of a stock item equals its Quantity).
/// </summary>
/// <remarks>
/// Supporting entity (a log), not counted toward the minimum of 10 (course rule 9). It feeds the item card (reserve R2).
///
/// Design: instead of one generic "ReferenceId" (which could point anywhere, unchecked), there is one nullable FOREIGN
/// KEY per source document, so the database guarantees that the referenced document exists. #13 added
/// <see cref="GoodsReceiptItemId"/>, #15 added <see cref="DispenseItemId"/>; StockTransferId (#19) and WriteOffId (#20)
/// are added by the issues that create those tables. Exactly one of them is set, matching <see cref="Type"/>.
/// Created only through the factory methods (one per type); never changed afterwards.
/// </remarks>
public class StockMovementEntity : BaseEntity
{
    /// <summary>For EF Core only.</summary>
    private StockMovementEntity() { }

    /// <summary>FK to the stock item whose quantity changed.</summary>
    public int StockItemId { get; private set; }

    /// <summary>Navigation to the stock item.</summary>
    public StockItemEntity StockItem { get; private set; } = null!;

    /// <summary>Why it changed.</summary>
    public StockMovementType Type { get; private set; }

    /// <summary>Signed change in packs: positive for receipts, negative for dispensing, write-offs, transfers out.</summary>
    public int QuantityChange { get; private set; }

    /// <summary>When it happened, UTC.</summary>
    public DateTime OccurredAt { get; private set; }

    /// <summary>FK to the user who caused the change.</summary>
    public int UserId { get; private set; }

    /// <summary>Navigation to that user.</summary>
    public MarketUserEntity User { get; private set; } = null!;

    /// <summary>Source document of a <see cref="StockMovementType.Receipt"/>; null for every other type.</summary>
    public int? GoodsReceiptItemId { get; private set; }

    /// <summary>Navigation to the receipt row.</summary>
    public GoodsReceiptItemEntity? GoodsReceiptItem { get; private set; }

    /// <summary>Polica (#15): source document of a <see cref="StockMovementType.Dispense"/>; null for every other type.</summary>
    public int? DispenseItemId { get; private set; }

    /// <summary>Navigation to the dispense row (and through it to the dispense: number, pharmacist, prescription).</summary>
    public DispenseItemEntity? DispenseItem { get; private set; }

    /// <summary>
    /// The movement of one goods receipt row: +Quantity of the row, linked to it. The stock item and the receipt row
    /// may be new (Id 0); EF Core fills the FKs from the navigations on save.
    /// </summary>
    public static StockMovementEntity ForReceipt(
        StockItemEntity stockItem, GoodsReceiptItemEntity receiptItem, int userId, DateTime occurredAtUtc) => new()
    {
        StockItem = stockItem,
        StockItemId = stockItem.Id,
        Type = StockMovementType.Receipt,
        QuantityChange = receiptItem.Quantity,
        OccurredAt = occurredAtUtc,
        UserId = userId,
        GoodsReceiptItem = receiptItem,
        GoodsReceiptItemId = receiptItem.Id
    };

    /// <summary>
    /// Polica (#15): the movement of one dispense row: MINUS the dispensed packs of that batch, linked to the row.
    /// One per DispenseItem (one per batch the FEFO allocator used), so a line that took packs from two lots writes two
    /// movements, one on each stock item. The stock item exists (Id set); the dispense row is new (Id 0), and EF Core
    /// fills DispenseItemId from the navigation on save.
    /// </summary>
    public static StockMovementEntity ForDispense(
        StockItemEntity stockItem, DispenseItemEntity dispenseItem, int userId, DateTime occurredAtUtc) => new()
    {
        StockItem = stockItem,
        StockItemId = stockItem.Id,
        Type = StockMovementType.Dispense,
        // Signed: the stock goes DOWN. The sum of all movements of a stock item stays equal to its Quantity.
        QuantityChange = -dispenseItem.Quantity,
        OccurredAt = occurredAtUtc,
        UserId = userId,
        DispenseItem = dispenseItem,
        DispenseItemId = dispenseItem.Id
    };
}
