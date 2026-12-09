namespace Market.Application.Modules.Transfers.Commands.Request;

/// <summary>
/// Polica (#18): POST api/transfers. The source pharmacy's manager asks to move packs of one batch to another pharmacy
/// (the last step of the transfer stepper). Returns the new transfer's Id; its status is Requested.
/// </summary>
/// <remarks>
/// The source pharmacy is not in the body: it is the pharmacy of the stock item, and that must be the manager's own
/// pharmacy (checked in the handler), so nobody can request a transfer of another pharmacy's stock.
/// </remarks>
public sealed class RequestStockTransferCommand : IRequest<int>
{
    /// <summary>The stock item to move from: one batch in the manager's own pharmacy (step 1 of the stepper).</summary>
    public required int StockItemId { get; init; }

    /// <summary>The destination pharmacy: active, not the source (step 2).</summary>
    public required int ToPharmacyId { get; init; }

    /// <summary>Packs to move: more than 0 and at most the available quantity (step 1).</summary>
    public required int Quantity { get; init; }

    /// <summary>Why, max 500 characters (step 3). Required.</summary>
    public string? Reason { get; init; }
}
