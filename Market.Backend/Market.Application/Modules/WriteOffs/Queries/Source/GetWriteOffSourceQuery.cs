namespace Market.Application.Modules.WriteOffs.Queries.Source;

/// <summary>
/// Polica (#20): GET api/write-offs/source/{stockItemId}. The batch the "Predloži otpis" dialog is opened for, with how
/// many packs can still be proposed (the maximum of the quantity field).
/// </summary>
public sealed class GetWriteOffSourceQuery : IRequest<GetWriteOffSourceQueryDto>
{
    public required int StockItemId { get; init; }
}
