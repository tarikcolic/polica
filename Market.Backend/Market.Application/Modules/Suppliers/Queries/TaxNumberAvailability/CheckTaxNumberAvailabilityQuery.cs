namespace Market.Application.Modules.Suppliers.Queries.TaxNumberAvailability;

/// <summary>
/// Polica (#9): GET api/suppliers/tax-number-available?value=4200000000012&amp;excludeId=5.
/// Is this JIB still free? Called by the Angular async validator while the administrator types.
/// </summary>
/// <remarks>
/// Adapted from the starter's CheckProductNameAvailabilityQuery (products name-available).
/// Only a convenience for the form: create and update check the same rule again (SupplierRuleChecks), so the server
/// stays the source of truth even when this endpoint is never called.
/// </remarks>
public sealed class CheckTaxNumberAvailabilityQuery : IRequest<CheckTaxNumberAvailabilityQueryDto>
{
    /// <summary>The JIB to check: exactly 13 digits.</summary>
    public string Value { get; init; } = string.Empty;

    /// <summary>
    /// The supplier being edited, which is not a duplicate of itself. Not sent on the create page.
    /// </summary>
    public int? ExcludeId { get; init; }
}
