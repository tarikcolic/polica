namespace Market.Application.Modules.WriteOffs.Commands.Propose;

/// <summary>
/// Polica (#20): POST api/write-offs. A pharmacist or manager proposes to write off packs of one batch of their own
/// pharmacy (the "Predloži otpis" dialog). Returns the new write-off's Id; its status is Pending.
/// </summary>
/// <remarks>
/// Example: <c>{ "stockItemId": 14, "writeOffReasonId": 1, "quantity": 6, "note": null }</c>.
/// No PharmacyId and no price in the body: the pharmacy is the stock item's (it must be the user's own, checked in the
/// handler), and the cost is taken only when the manager approves.
/// </remarks>
public sealed class ProposeWriteOffCommand : IRequest<int>
{
    /// <summary>The stock item (batch in the user's own pharmacy) to write off from.</summary>
    public required int StockItemId { get; init; }

    /// <summary>The reason from the code list (#6).</summary>
    public required int WriteOffReasonId { get; init; }

    /// <summary>Packs: more than 0 and at most the available quantity (shelf minus other pending proposals).</summary>
    public required int Quantity { get; init; }

    /// <summary>Explanation, max 500 characters; required when the reason has RequiresNote.</summary>
    public string? Note { get; init; }
}
