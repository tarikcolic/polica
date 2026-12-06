using Market.Application.Modules.Employees.Common;

namespace Market.Application.Modules.Employees.Commands.Update;

/// <summary>
/// Polica (#8): format rules for <see cref="UpdateEmployeeCommand"/>: the shared employee rules, and a positive Id.
/// </summary>
public sealed class UpdateEmployeeCommandValidator : AbstractValidator<UpdateEmployeeCommand>
{
    public UpdateEmployeeCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Id mora biti pozitivan broj.");

        // Name, email, role and the role-pharmacy rule: shared with the create command (EmployeeFieldsValidator).
        Include(new EmployeeFieldsValidator());
    }
}
