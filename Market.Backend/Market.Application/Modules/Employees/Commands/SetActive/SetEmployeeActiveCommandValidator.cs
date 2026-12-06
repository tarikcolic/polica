namespace Market.Application.Modules.Employees.Commands.SetActive;

/// <summary>
/// Polica (#8): rejects a non-positive Id with 400 before the database is queried.
/// </summary>
public sealed class SetEmployeeActiveCommandValidator : AbstractValidator<SetEmployeeActiveCommand>
{
    public SetEmployeeActiveCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Id mora biti pozitivan broj.");
    }
}
