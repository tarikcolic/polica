namespace Market.Application.Modules.Dispensing.Queries.GetById;

/// <summary>
/// Polica (#15): rejects a non-positive Id with 400 before the database is queried.
/// </summary>
public sealed class GetDispenseByIdQueryValidator : AbstractValidator<GetDispenseByIdQuery>
{
    public GetDispenseByIdQueryValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Id mora biti pozitivan broj.");
    }
}
