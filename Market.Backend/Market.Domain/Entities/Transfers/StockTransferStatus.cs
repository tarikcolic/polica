namespace Market.Domain.Entities.Transfers;

/// <summary>
/// Polica (#18): the life cycle of a transfer of packs of one batch from one pharmacy to another (transfer između
/// apoteka).
/// </summary>
/// <remarks>
/// Allowed transitions (issue #18), each one a method on <see cref="StockTransferEntity"/>:
/// <code>
/// Request() ──► Requested ──Approve()──► Approved ──Ship() (#19)──► Shipped ──Receive() (#19)──► Received
///                   │                       │
///                   ├──Reject()──► Rejected │
///                   └──Cancel()──► Cancelled ◄──Cancel() (by the source, before shipping)
/// </code>
/// Rejected, Received and Cancelled are final. Stock quantities do NOT change in any #18 transition; they change at
/// Ship (source, TransferOut) and Receive (destination, TransferIn) in #19. Shipped = "in transit": the packs are off the
/// source shelf and not yet on the destination's.
/// Stored as an int column and sent over JSON as a number, like PurchaseOrderStatus (#12); the explicit values keep the
/// numbers stable, and the Angular enum (transfers-api.model.ts) uses the same numbers.
/// </remarks>
public enum StockTransferStatus
{
    /// <summary>Zatražen: the source manager asked for it; waiting for the destination manager's decision.</summary>
    Requested = 1,

    /// <summary>Odobren: the destination manager accepted it; waiting to be shipped (#19). Can still be cancelled.</summary>
    Approved = 2,

    /// <summary>Odbijen: the destination manager refused it, with a note. Final status.</summary>
    Rejected = 3,

    /// <summary>Otpremljen: the packs left the source pharmacy and are on the way (#19). Cannot be cancelled any more.</summary>
    Shipped = 4,

    /// <summary>Zaprimljen: the packs arrived in the destination pharmacy (#19). Final status.</summary>
    Received = 5,

    /// <summary>Otkazan: the source withdrew it before shipping (from Requested or Approved). Final status.</summary>
    Cancelled = 6
}
