namespace Market.Application.Modules.Dispensing.Queries.GetById;

/// <summary>
/// Polica (#15): GET api/dispenses/{id}. One dispense with its rows (which lots were used), for the detail page.
/// </summary>
public sealed class GetDispenseByIdQuery : IRequest<GetDispenseByIdQueryDto>
{
    public required int Id { get; init; }
}
