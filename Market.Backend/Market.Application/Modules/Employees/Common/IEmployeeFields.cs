namespace Market.Application.Modules.Employees.Common;

/// <summary>
/// Polica (#8): the fields that CreateEmployeeCommand and UpdateEmployeeCommand have in common.
/// </summary>
/// <remarks>
/// It exists so the format rules are written once: <see cref="EmployeeFieldsValidator"/> validates this interface,
/// and both command validators pull those rules in with Include(...). FluentValidation's IValidator&lt;in T&gt; is
/// contravariant, so a validator for the interface also validates every class that implements it.
/// </remarks>
public interface IEmployeeFields
{
    string Firstname { get; }
    string Lastname { get; }

    /// <summary>Login name of the employee. Stored trimmed and in lowercase; unique among users that are not deleted.</summary>
    string Email { get; }

    /// <summary>Exactly one role; stored in the starter's IsAdmin / IsManager / IsEmployee flags (MarketUserEntity.SetRole).</summary>
    UserRole Role { get; }

    /// <summary>null for <see cref="UserRole.Administrator"/>; required for a manager and a pharmacist.</summary>
    int? PharmacyId { get; }
}
