using Market.Application.Modules.Suppliers.Common;

namespace Market.Application.Modules.Suppliers.Commands.Create;

/// <summary>
/// Polica (#9): format rules for <see cref="CreateSupplierCommand"/>, all shared with the update command
/// (SupplierFieldsValidator).
/// </summary>
public sealed class CreateSupplierCommandValidator : AbstractValidator<CreateSupplierCommand>
{
    public CreateSupplierCommandValidator()
    {
        Include(new SupplierFieldsValidator());
    }
}
