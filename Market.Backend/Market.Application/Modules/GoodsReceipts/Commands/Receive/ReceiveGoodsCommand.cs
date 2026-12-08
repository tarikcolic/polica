namespace Market.Application.Modules.GoodsReceipts.Commands.Receive;

/// <summary>
/// Polica (#13): request body of POST api/purchase-orders/{id}/receipts. One goods receipt = one supplier delivery
/// note with one or more batch rows. Step 2 of the main flow (#3).
/// </summary>
/// <remarks>
/// Example: delivery note "OTP-778" brings 20 packs of Paracetamol in lot A123 and 10 more in lot A124 (two rows for the
/// same order line), plus 12 packs of Ibuprofen in lot B9.
/// MediatR runs <see cref="ReceiveGoodsCommandValidator"/> (format and date rules), then
/// <see cref="ReceiveGoodsCommandHandler"/> (rules that need the order, the settings and the stored batches).
/// </remarks>
public sealed class ReceiveGoodsCommand : IRequest<Unit>
{
    /// <summary>From the route ({id}); [JsonIgnore] keeps it out of the body, the controller sets it.</summary>
    [JsonIgnore]
    public int PurchaseOrderId { get; set; }

    /// <summary>Number of the supplier's delivery note (otpremnica), e.g. "OTP-2026-778". Required, max 50.</summary>
    public required string DeliveryNoteNumber { get; init; }

    /// <summary>1 to 100 batch rows.</summary>
    public required List<ReceiveGoodsRowInput> Rows { get; init; }
}

/// <summary>
/// Polica (#13): one batch row of a receipt: which order line it delivers, which lot, its dates, how many packs and at
/// what price.
/// </summary>
public sealed class ReceiveGoodsRowInput
{
    /// <summary>Id of a line of THIS purchase order (the medication comes from the line).</summary>
    public required int PurchaseOrderItemId { get; init; }

    /// <summary>Lot number from the box; compared trimmed and in uppercase.</summary>
    public required string LotNumber { get; init; }

    /// <summary>"yyyy-MM-dd". Nullable only so a missing date gives a readable field error ("obavezan").</summary>
    public DateOnly? ManufactureDate { get; init; }

    /// <summary>"yyyy-MM-dd". After the manufacture day and at least MinShelfLifeOnReceiptDays (Settings) from today.</summary>
    public DateOnly? ExpiryDate { get; init; }

    /// <summary>Packs, more than 0; all rows of a line together at most what is still open on that line.</summary>
    public required int Quantity { get; init; }

    /// <summary>Purchase price per pack in KM, more than 0, at most 4 decimals.</summary>
    public required decimal UnitCost { get; init; }
}
