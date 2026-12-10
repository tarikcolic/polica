using Market.Domain.Common;
using Market.Domain.Entities.Dispensing;
using Market.Domain.Entities.Identity;
using Market.Domain.Entities.PurchaseOrders;
using Market.Domain.Entities.Transfers;
using Market.Domain.Entities.WriteOffs;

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
/// <see cref="GoodsReceiptItemId"/>, #15 added <see cref="DispenseItemId"/>, #19 added <see cref="StockTransferId"/>,
/// #20 added <see cref="WriteOffId"/>. Exactly one of them is set, matching <see cref="Type"/>.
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
    /// Polica (#19): source document of a <see cref="StockMovementType.TransferOut"/> or
    /// <see cref="StockMovementType.TransferIn"/>; null for every other type. One transfer has at most two movements: the
    /// TransferOut on the source stock item (at Ship) and the TransferIn on the destination stock item (at Receive); the
    /// unique index (StockTransferId, Type) guarantees it in the database.
    /// </summary>
    public int? StockTransferId { get; private set; }

    /// <summary>Navigation to the transfer (and through it to both pharmacies, the batch and who shipped / received).</summary>
    public StockTransferEntity? StockTransfer { get; private set; }

    /// <summary>
    /// Polica (#20): source document of a <see cref="StockMovementType.WriteOff"/>; null for every other type. One
    /// approved write-off has exactly one movement (unique index on WriteOffId).
    /// </summary>
    public int? WriteOffId { get; private set; }

    /// <summary>Navigation to the write-off (reason, note, who proposed and approved it).</summary>
    public WriteOffEntity? WriteOff { get; private set; }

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

    /// <summary>
    /// Polica (#19): the movement of a SHIPPED transfer in the source pharmacy: MINUS the shipped packs, on the source
    /// stock item, linked to the transfer. Written by ShipStockTransferCommandHandler right after
    /// StockTransferEntity.Ship has taken the packs off the shelf, in the same SaveChangesAsync.
    /// </summary>
    public static StockMovementEntity ForTransferOut(StockTransferEntity transfer, int userId, DateTime occurredAtUtc) => new()
    {
        StockItem = transfer.FromStockItem,
        StockItemId = transfer.FromStockItemId,
        Type = StockMovementType.TransferOut,
        // Signed: the source stock goes DOWN by the whole transfer (a transfer is never shipped in parts).
        QuantityChange = -transfer.Quantity,
        OccurredAt = occurredAtUtc,
        UserId = userId,
        StockTransfer = transfer,
        StockTransferId = transfer.Id
    };

    /// <summary>
    /// Polica (#19): the movement of a RECEIVED transfer in the destination pharmacy: PLUS the packs, on the destination
    /// stock item of the same batch, linked to the same transfer as its TransferOut. The destination stock item may be
    /// new (Id 0, created by the receipt); EF Core fills StockItemId from the navigation on save.
    /// </summary>
    public static StockMovementEntity ForTransferIn(
        StockItemEntity destinationStockItem, StockTransferEntity transfer, int userId, DateTime occurredAtUtc) => new()
    {
        StockItem = destinationStockItem,
        StockItemId = destinationStockItem.Id,
        Type = StockMovementType.TransferIn,
        // Signed: the destination stock goes UP by the same number the source went down at Ship.
        QuantityChange = transfer.Quantity,
        OccurredAt = occurredAtUtc,
        UserId = userId,
        StockTransfer = transfer,
        StockTransferId = transfer.Id
    };

    /// <summary>
    /// Polica (#20): the movement of an APPROVED write-off: MINUS the written-off packs, on its stock item, linked to the
    /// write-off. Written by ApproveWriteOffCommandHandler right after WriteOffEntity.Approve, in the same SaveChangesAsync.
    /// </summary>
    public static StockMovementEntity ForWriteOff(WriteOffEntity writeOff, int userId, DateTime occurredAtUtc) => new()
    {
        StockItem = writeOff.StockItem,
        StockItemId = writeOff.StockItemId,
        Type = StockMovementType.WriteOff,
        // Signed: the stock goes DOWN by the whole write-off.
        QuantityChange = -writeOff.Quantity,
        OccurredAt = occurredAtUtc,
        // The manager who approved it: the packs leave the shelf by their decision.
        UserId = userId,
        WriteOff = writeOff,
        WriteOffId = writeOff.Id
    };
}
