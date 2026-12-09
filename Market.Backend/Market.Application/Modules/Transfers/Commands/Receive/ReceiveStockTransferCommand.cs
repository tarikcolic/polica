namespace Market.Application.Modules.Transfers.Commands.Receive;

/// <summary>
/// Polica (#19): POST api/transfers/{id}/receive (no body). A manager or pharmacist of the DESTINATION pharmacy confirms
/// that the packs arrived: Shipped → Received. The packs are added to the destination's stock of the same batch
/// (TransferIn).
/// </summary>
public sealed class ReceiveStockTransferCommand : IRequest<Unit>
{
    public required int Id { get; init; }
}
