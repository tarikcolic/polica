namespace Market.Application.Modules.Transfers.Queries.Source;

/// <summary>
/// Polica (#18): GET api/transfers/source/{stockItemId}. What step 1 of the transfer stepper needs to know about the
/// batch to move: lot, expiry, packs on the shelf, packs already promised to open transfers and the AVAILABLE quantity
/// (the maximum of the quantity field).
/// </summary>
/// <remarks>
/// Called when the stepper opens with ?stockItemId=… (from an alert row or the stock overview: "request from an alert
/// row prefills the batch", acceptance criterion of #18) and when the manager picks another batch in step 1.
/// Only the manager of the batch's pharmacy may ask (the handler checks it): it is the start of a request.
/// </remarks>
public sealed class GetTransferSourceQuery : IRequest<GetTransferSourceQueryDto>
{
    /// <summary>The stock item: from the route.</summary>
    public required int StockItemId { get; init; }
}
