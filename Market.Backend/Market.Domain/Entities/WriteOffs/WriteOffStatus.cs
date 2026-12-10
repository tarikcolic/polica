namespace Market.Domain.Entities.WriteOffs;

/// <summary>
/// Polica (#20): the life cycle of a write-off (otpis).
/// </summary>
/// <remarks>
/// Allowed transitions, each one a method on <see cref="WriteOffEntity"/>:
/// <code>
/// Propose() ──► Pending ──Approve()──► Approved   (stock goes down, StockMovement WriteOff, cost snapshot)
///                  └──────Reject()───► Rejected   (with a note; stock does not change)
/// </code>
/// Approved and Rejected are final. Stored as an int column and sent over JSON as a number, like StockTransferStatus
/// (#18); the explicit values keep the numbers stable, and the Angular enum (write-offs-api.model.ts) uses the same ones.
/// </remarks>
public enum WriteOffStatus
{
    /// <summary>Na čekanju: proposed by a pharmacist or manager; waiting for the manager's decision. Stock unchanged.</summary>
    Pending = 1,

    /// <summary>Odobren: the manager approved it; the packs left the shelf and the loss is valued. Final status.</summary>
    Approved = 2,

    /// <summary>Odbijen: the manager refused it, with a note. Final status; stock unchanged.</summary>
    Rejected = 3
}
