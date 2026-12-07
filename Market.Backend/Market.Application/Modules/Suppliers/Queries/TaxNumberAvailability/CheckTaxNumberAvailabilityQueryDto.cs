namespace Market.Application.Modules.Suppliers.Queries.TaxNumberAvailability;

/// <summary>
/// Polica (#9): answer of the JIB availability check: { "available": true } when no other supplier has it.
/// An object rather than a bare true/false, so a field can be added later without breaking the client.
/// </summary>
public sealed class CheckTaxNumberAvailabilityQueryDto
{
    public required bool Available { get; init; }
}
