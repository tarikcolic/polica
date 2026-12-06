using Market.Application.Modules.Employees.Common;

namespace Market.Application.Modules.Employees.Commands.Update;

/// <summary>
/// Polica (#8): request body of PUT api/employees/{id}. Changes an employee's name, email, role and pharmacy.
/// </summary>
/// <remarks>
/// Not here, on purpose:
/// <list type="bullet">
/// <item>Password: an existing employee changes their own on "My profile"; the administrator never sees or sets it
/// after the account is created.</item>
/// <item>Active flag (IsEnabled): only the activate/deactivate endpoints change it, because deactivation has its own
/// rules (not your own account; all sessions are closed). If PUT could set it, those rules could be bypassed.</item>
/// </list>
/// </remarks>
public sealed class UpdateEmployeeCommand : IRequest<Unit>, IEmployeeFields
{
    /// <summary>
    /// Taken from the route ({id}), not from the body: [JsonIgnore] hides it from the JSON and Swagger, and the
    /// controller sets it (command.Id = id) before sending the command. Same as UpdatePharmacyCommand.
    /// </summary>
    [JsonIgnore]
    public int Id { get; set; }

    /// <summary>Required; max 100.</summary>
    public required string Firstname { get; set; }

    /// <summary>Required; max 100.</summary>
    public required string Lastname { get; set; }

    /// <summary>Required; max 200; valid email; unique among the other users.</summary>
    public required string Email { get; set; }

    /// <summary>1 = Administrator, 2 = Manager, 3 = Pharmacist.</summary>
    public required UserRole Role { get; set; }

    /// <summary>Must be null for an administrator; required for a manager and a pharmacist.</summary>
    public int? PharmacyId { get; set; }
}
