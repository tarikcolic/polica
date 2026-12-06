namespace Market.Application.Modules.Employees.Queries.GetById;

/// <summary>
/// Polica (#8): rejects a non-positive Id with 400 before the database is queried.
/// </summary>
public sealed class GetEmployeeByIdQueryValidator : AbstractValidator<GetEmployeeByIdQuery>
{
    public GetEmployeeByIdQueryValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Id mora biti pozitivan broj.");
    }
}
