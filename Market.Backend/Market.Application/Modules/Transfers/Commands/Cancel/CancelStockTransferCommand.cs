namespace Market.Application.Modules.Transfers.Commands.Cancel;

/// <summary>
/// Polica (#18): POST api/transfers/{id}/cancel (no body). The source pharmacy's manager withdraws the transfer before it
/// is shipped: Requested / Approved → Cancelled.
/// </summary>
public sealed class CancelStockTransferCommand : IRequest<Unit>
{
    public required int Id { get; init; }
}
