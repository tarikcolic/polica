using Market.Application.Modules.Employees.Common;

namespace Market.Application.Modules.Employees.Commands.Create;

/// <summary>
/// Polica (#8): request body of POST api/employees. The administrator creates an employee account and gets its Id.
/// </summary>
/// <remarks>
/// Polica has no self-registration: every account is created here. A new account is always active (IsEnabled);
/// only the activate/deactivate endpoints change that.
/// MediatR runs <see cref="CreateEmployeeCommandValidator"/> first (format rules), then
/// <see cref="CreateEmployeeCommandHandler"/> (rules that need the database).
/// </remarks>
public sealed class CreateEmployeeCommand : IRequest<int>, IEmployeeFields
{
    /// <summary>Required; max 100.</summary>
    public required string Firstname { get; set; }

    /// <summary>Required; max 100.</summary>
    public required string Lastname { get; set; }

    /// <summary>Required; max 200; valid email; unique (handler).</summary>
    public required string Email { get; set; }

    /// <summary>1 = Administrator, 2 = Manager, 3 = Pharmacist.</summary>
    public required UserRole Role { get; set; }

    /// <summary>Must be null for an administrator; required (an active pharmacy) for a manager and a pharmacist.</summary>
    public int? PharmacyId { get; set; }

    /// <summary>
    /// Initial password, which the administrator gives to the employee. The same rule as every other new password
    /// (PasswordRules.ValidPassword). The employee can change it later on "My profile" (change password).
    /// Stored only as a hash (IPasswordHasher), never as plain text.
    /// </summary>
    public required string Password { get; set; }
}
