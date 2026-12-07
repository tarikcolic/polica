namespace Market.Application.Modules.Suppliers.Commands.SetActive;

/// <summary>
/// Polica (#9): rejects a non-positive Id with 400 before the database is queried.
/// </summary>
public sealed class SetSupplierActiveCommandValidator : AbstractValidator<SetSupplierActiveCommand>
{
    public SetSupplierActiveCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Id mora biti pozitivan broj.");
    }
}
