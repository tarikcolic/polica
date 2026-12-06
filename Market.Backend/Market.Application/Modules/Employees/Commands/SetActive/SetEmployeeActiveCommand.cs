namespace Market.Application.Modules.Employees.Commands.SetActive;

/// <summary>
/// Polica (#8): activates or deactivates an employee account. Sent by two endpoints without a body:
/// POST api/employees/{id}/activate (IsActive = true) and POST api/employees/{id}/deactivate (IsActive = false).
/// </summary>
/// <remarks>
/// "Active" is the starter's IsEnabled column (the issue says to reuse the starter's flag rather than add IsActive).
/// A disabled user cannot log in (LoginCommandHandler) and their tokens are rejected (JWT check in Market.API).
/// One command with a flag, like SetPharmacyActiveCommand in #7.
/// </remarks>
public sealed class SetEmployeeActiveCommand : IRequest<Unit>
{
    public required int Id { get; init; }

    /// <summary>true = activate, false = deactivate.</summary>
    public required bool IsActive { get; init; }
}
