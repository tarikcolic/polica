using Market.Application.Modules.Suppliers.Common;

namespace Market.Application.Modules.Suppliers.Commands.Update;

/// <summary>
/// Polica (#9): format rules for <see cref="UpdateSupplierCommand"/>: a positive Id and the shared supplier rules.
/// </summary>
public sealed class UpdateSupplierCommandValidator : AbstractValidator<UpdateSupplierCommand>
{
    public UpdateSupplierCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Id mora biti pozitivan broj.");

        Include(new SupplierFieldsValidator());
    }
}
