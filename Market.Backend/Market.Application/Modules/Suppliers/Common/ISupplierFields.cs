namespace Market.Application.Modules.Suppliers.Common;

/// <summary>
/// Polica (#9): the fields that CreateSupplierCommand and UpdateSupplierCommand have in common.
/// </summary>
/// <remarks>
/// Same idea as IEmployeeFields (#8): <see cref="SupplierFieldsValidator"/> validates this interface once, and both
/// command validators pull the rules in with Include(...) (FluentValidation's IValidator&lt;in T&gt; is contravariant,
/// so a validator for the interface also validates every class that implements it).
/// </remarks>
public interface ISupplierFields
{
    string Name { get; }

    /// <summary>JIB: exactly 13 digits; unique among suppliers that are not deleted.</summary>
    string TaxNumber { get; }

    string Email { get; }
    string Phone { get; }
    string Address { get; }

    /// <summary>Must be an existing city (handler).</summary>
    int CityId { get; }
}
