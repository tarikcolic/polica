namespace Market.Application.Modules.Transfers.Commands.Approve;

/// <summary>
/// Polica (#18): POST api/transfers/{id}/approve (no body). The destination pharmacy's manager accepts the packs:
/// Requested → Approved. The packs are then shipped by the source (#19).
/// </summary>
public sealed class ApproveStockTransferCommand : IRequest<Unit>
{
    public required int Id { get; init; }
}
