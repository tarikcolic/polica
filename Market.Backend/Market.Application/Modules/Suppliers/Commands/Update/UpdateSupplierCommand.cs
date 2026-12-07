using Market.Application.Modules.Suppliers.Common;

namespace Market.Application.Modules.Suppliers.Commands.Update;

/// <summary>
/// Polica (#9): request body of PUT api/suppliers/{id}. Replaces the supplier's data.
/// </summary>
/// <remarks>
/// IsActive is deliberately NOT here: deactivation has its own endpoint and, from #12 on, its own rule
/// ("not while the supplier has an open purchase order"), which a PUT with isActive = false would bypass.
/// </remarks>
public sealed class UpdateSupplierCommand : IRequest<Unit>, ISupplierFields
{
    /// <summary>
    /// Taken from the route ({id}), not from the body: [JsonIgnore] hides it from the JSON and Swagger, and the
    /// controller sets it (command.Id = id) before sending the command.
    /// </summary>
    [JsonIgnore]
    public int Id { get; set; }

    /// <summary>Required; max 150.</summary>
    public required string Name { get; set; }

    /// <summary>JIB: exactly 13 digits; unique among the OTHER suppliers.</summary>
    public required string TaxNumber { get; set; }

    /// <summary>Required; max 200; valid email.</summary>
    public required string Email { get; set; }

    /// <summary>Required; max 30.</summary>
    public required string Phone { get; set; }

    /// <summary>Required; max 200.</summary>
    public required string Address { get; set; }

    /// <summary>Required; must be an existing city.</summary>
    public required int CityId { get; set; }
}
