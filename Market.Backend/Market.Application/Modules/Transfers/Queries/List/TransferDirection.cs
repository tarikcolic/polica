namespace Market.Application.Modules.Transfers.Queries.List;

/// <summary>
/// Polica (#18): which side of a transfer a pharmacy is on; the two tabs of the transfers screen ("Odlazni" / "Dolazni").
/// </summary>
/// <remarks>
/// A query concept only (not stored): a transfer has no direction of its own; it is OUTGOING for the source pharmacy and
/// INCOMING for the destination. Sent as a number in the URL (direction=1), like the other enums.
/// </remarks>
public enum TransferDirection
{
    /// <summary>The pharmacy is the SOURCE (its stock item is being moved away): it requests, can cancel, and ships (#19).</summary>
    Outgoing = 1,

    /// <summary>The pharmacy is the DESTINATION: it approves or rejects, and receives (#19); in-transit packs show here.</summary>
    Incoming = 2
}
