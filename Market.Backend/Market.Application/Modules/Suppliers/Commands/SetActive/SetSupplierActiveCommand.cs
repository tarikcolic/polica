namespace Market.Application.Modules.Suppliers.Commands.SetActive;

/// <summary>
/// Polica (#9): activates or deactivates a supplier. Sent by two endpoints without a body:
/// POST api/suppliers/{id}/activate (IsActive = true) and POST api/suppliers/{id}/deactivate (IsActive = false).
/// One command with a flag, like SetPharmacyActiveCommand (#7).
/// </summary>
public sealed class SetSupplierActiveCommand : IRequest<Unit>
{
    public required int Id { get; init; }

    /// <summary>true = activate, false = deactivate.</summary>
    public required bool IsActive { get; init; }
}
