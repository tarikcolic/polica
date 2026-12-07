using Market.Application.Modules.Suppliers.Common;

namespace Market.Application.Modules.Suppliers.Commands.Create;

/// <summary>
/// Polica (#9): request body of POST api/suppliers. Creates a supplier and returns its new Id.
/// </summary>
/// <remarks>
/// MediatR runs <see cref="CreateSupplierCommandValidator"/> first (format rules), then
/// <see cref="CreateSupplierCommandHandler"/> (unique JIB, existing city).
/// There is no IsActive here: a new supplier is always active; only the activate/deactivate endpoints change it.
/// </remarks>
public sealed class CreateSupplierCommand : IRequest<int>, ISupplierFields
{
    /// <summary>Required; max 150.</summary>
    public required string Name { get; set; }

    /// <summary>JIB: exactly 13 digits; unique (handler).</summary>
    public required string TaxNumber { get; set; }

    /// <summary>Required; max 200; valid email.</summary>
    public required string Email { get; set; }

    /// <summary>Required; max 30; digits, spaces and + - / ( ).</summary>
    public required string Phone { get; set; }

    /// <summary>Required; max 200.</summary>
    public required string Address { get; set; }

    /// <summary>Required; must be an existing city (handler).</summary>
    public required int CityId { get; set; }
}
