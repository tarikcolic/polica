using Market.Domain.Common;
using Market.Domain.Entities.Identity;
using Market.Domain.Entities.Stock;

namespace Market.Domain.Entities.PurchaseOrders;

/// <summary>
/// Polica (#13): one row of a goods receipt (stavka prijema): "on delivery note OTP-778, 20 packs of lot A123 arrived
/// for this purchase order line, at 2.40 KM per pack, received by Amra on 08.12.2026.".
/// </summary>
/// <remarks>
/// Counted entity (C8 in the ER diagram). It is the document behind a receipt: it links the ORDER side
/// (<see cref="PurchaseOrderItemId"/>: which line was delivered) with the STOCK side (<see cref="BatchId"/>: which lot
/// arrived), and the StockMovement of the receipt points back to it.
/// One purchase order line can have several rows: two lots of the same medication in one delivery, or the rest of the
/// order in a later delivery. The sum of the rows of a line is PurchaseOrderItem.ReceivedQuantity.
/// Never changed after it is saved (a receipt is a fact); everything is set once in <see cref="Create"/>.
/// </remarks>
public class GoodsReceiptItemEntity : BaseEntity
{
    /// <summary>For EF Core only. Code creates rows with <see cref="Create"/>.</summary>
    private GoodsReceiptItemEntity() { }

    /// <summary>FK to the delivered purchase order line (#12).</summary>
    public int PurchaseOrderItemId { get; private set; }

    /// <summary>Navigation to the line (and through it to the order).</summary>
    public PurchaseOrderItemEntity PurchaseOrderItem { get; private set; } = null!;

    /// <summary>FK to the batch that arrived.</summary>
    public int BatchId { get; private set; }

    /// <summary>Navigation to the batch (lot number and dates).</summary>
    public BatchEntity Batch { get; private set; } = null!;

    /// <summary>Received packs, more than 0.</summary>
    public int Quantity { get; private set; }

    /// <summary>Purchase price per pack in KM from the supplier's delivery note, decimal(18,4), more than 0.</summary>
    public decimal UnitCost { get; private set; }

    /// <summary>Number of the supplier's delivery note (otpremnica), e.g. "OTP-2026-778". Max 50.</summary>
    public string DeliveryNoteNumber { get; private set; } = string.Empty;

    /// <summary>When the goods were received, UTC.</summary>
    public DateTime ReceivedAt { get; private set; }

    /// <summary>FK to the user (pharmacist or manager) who received the goods.</summary>
    public int ReceivedById { get; private set; }

    /// <summary>Navigation to that user, for the receipt list on the order's detail page.</summary>
    public MarketUserEntity ReceivedBy { get; private set; } = null!;

    /// <summary>
    /// Creates a receipt row. The line and the batch are passed as objects: the batch may be new (Id still 0), and EF
    /// Core fills the FKs from the navigations when everything is saved together.
    /// </summary>
    public static GoodsReceiptItemEntity Create(
        PurchaseOrderItemEntity purchaseOrderItem,
        BatchEntity batch,
        int quantity,
        decimal unitCost,
        string deliveryNoteNumber,
        int receivedById,
        DateTime receivedAtUtc) => new()
    {
        PurchaseOrderItem = purchaseOrderItem,
        PurchaseOrderItemId = purchaseOrderItem.Id,
        Batch = batch,
        BatchId = batch.Id,
        Quantity = quantity,
        UnitCost = unitCost,
        DeliveryNoteNumber = deliveryNoteNumber.Trim(),
        ReceivedById = receivedById,
        ReceivedAt = receivedAtUtc
    };

    /// <summary>Limits shared by the EF configuration and the validators.</summary>
    public static class Constraints
    {
        public const int DeliveryNoteNumberMaxLength = 50;

        /// <summary>
        /// Upper limit of a unit cost in KM. Keeps quantity × cost far from the decimal(18,4) column limit; no real
        /// medication pack costs a million KM.
        /// </summary>
        public const decimal UnitCostMax = 1_000_000m;
    }
}
