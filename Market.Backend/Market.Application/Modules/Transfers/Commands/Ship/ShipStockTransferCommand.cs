namespace Market.Application.Modules.Transfers.Commands.Ship;

/// <summary>
/// Polica (#19): POST api/transfers/{id}/ship (no body). A manager or pharmacist of the SOURCE pharmacy sends the packs:
/// Approved → Shipped. The packs leave the source shelf at this moment (TransferOut) and are "in transit" until the
/// destination receives them.
/// </summary>
public sealed class ShipStockTransferCommand : IRequest<Unit>
{
    public required int Id { get; init; }
}
