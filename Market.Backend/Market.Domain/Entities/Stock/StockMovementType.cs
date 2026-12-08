namespace Market.Domain.Entities.Stock;

/// <summary>
/// Polica (#13): why the quantity of a stock item changed. Stored as an int; the numbers are fixed so old log rows keep
/// their meaning when a type is added.
/// </summary>
public enum StockMovementType
{
    /// <summary>Goods receipt from a supplier (#13): positive change, links to the GoodsReceiptItem.</summary>
    Receipt = 1,

    /// <summary>Dispensing to a patient (#15): negative change.</summary>
    Dispense = 2,

    /// <summary>Shipped to another pharmacy (#19): negative change in the source pharmacy.</summary>
    TransferOut = 3,

    /// <summary>Received from another pharmacy (#19): positive change in the destination pharmacy.</summary>
    TransferIn = 4,

    /// <summary>Approved write-off (#20): negative change.</summary>
    WriteOff = 5
}
