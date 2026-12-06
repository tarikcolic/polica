using Market.Application.Modules.Employees.Common;

namespace Market.Application.Modules.Employees.Commands.Create;

/// <summary>
/// Polica (#8): format rules for <see cref="CreateEmployeeCommand"/>, run by ValidationBehavior before the handler.
/// A failure → 400 "validation.error" with one field error per property, shown under the matching form field.
/// </summary>
public sealed class CreateEmployeeCommandValidator : AbstractValidator<CreateEmployeeCommand>
{
    public CreateEmployeeCommandValidator()
    {
        // Name, email, role and the role-pharmacy rule: shared with the update command (EmployeeFieldsValidator).
        Include(new EmployeeFieldsValidator());

        // Only on create: the update command has no password (an existing employee changes their own).
        // ValidPassword = at least 8 characters with a letter and a digit (Market.Application/Common/PasswordRules).
        RuleFor(x => x.Password).ValidPassword();
    }
}
