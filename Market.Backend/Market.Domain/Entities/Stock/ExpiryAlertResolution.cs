namespace Market.Domain.Entities.Stock;

/// <summary>
/// Polica (#16): what happened to the batch an expiry alert is about, i.e. whether the alert still needs attention.
/// </summary>
/// <remarks>
/// <see cref="None"/> = the packs are still on the shelf, the alert is OPEN. The other values are set automatically by
/// the operation that took the LAST pack of the stock item away (issue #16: "set by #19, #20 and #15 when the stock item
/// reaches zero by that route"):
/// <list type="bullet">
/// <item><see cref="SoldOut"/>: the last packs were dispensed (#15, CreateDispenseCommandHandler, added in #16);</item>
/// <item><see cref="Transferred"/>: the last packs were shipped to another pharmacy (#19);</item>
/// <item><see cref="WrittenOff"/>: the last packs were written off (#20).</item>
/// </list>
/// Resolution and acknowledgement are two different things: acknowledging means "a person has seen it", resolution
/// means "the stock is gone". The header badge counts alerts that are neither (decision for #16).
/// Stored as an int and sent over JSON as a number; the Angular enum (expiry-alerts-api.model.ts) uses the same numbers.
/// </remarks>
public enum ExpiryAlertResolution
{
    /// <summary>Still open: the stock item has packs.</summary>
    None = 0,

    /// <summary>The last packs were shipped to another pharmacy (#19).</summary>
    Transferred = 1,

    /// <summary>The last packs were written off with the manager's approval (#20).</summary>
    WrittenOff = 2,

    /// <summary>The last packs were dispensed to patients (#15).</summary>
    SoldOut = 3
}
