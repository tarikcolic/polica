namespace Market.Domain.Entities.PurchaseOrders;

/// <summary>
/// Polica (#12): the life cycle of a purchase order (narudžba dobavljaču).
/// </summary>
/// <remarks>
/// Allowed transitions (issue #12), each one a method on <see cref="PurchaseOrderEntity"/>:
/// <code>
/// Draft ──Send()──► Sent ──RegisterReceipt()──► PartiallyReceived ──RegisterReceipt()──► Received
///   │                 │       (all lines complete in one receipt) ─────────────────────────►
///   └──Cancel()──► Cancelled ◄──Cancel() (only while nothing has been received)
/// </code>
/// Stored as an int column (EF's default for enums) and sent over JSON as a number, like UserRole: the API has no
/// JsonStringEnumConverter. The explicit values keep the numbers stable; the Angular enum
/// (purchase-orders-api.model.ts) uses the same numbers.
/// </remarks>
public enum PurchaseOrderStatus
{
    /// <summary>Nacrt: the manager is still composing it. The only status in which header and lines may change.</summary>
    Draft = 1,

    /// <summary>Poslana: sent to the supplier (OrderedAt is set); goods are expected. Can still be cancelled.</summary>
    Sent = 2,

    /// <summary>Djelimično zaprimljena: some, but not all, ordered packs have arrived (#13). The order stays open.</summary>
    PartiallyReceived = 3,

    /// <summary>Zaprimljena: every line is fully received (#13). Final status.</summary>
    Received = 4,

    /// <summary>Otkazana: cancelled from Draft, or from Sent before anything arrived. Final status.</summary>
    Cancelled = 5
}
