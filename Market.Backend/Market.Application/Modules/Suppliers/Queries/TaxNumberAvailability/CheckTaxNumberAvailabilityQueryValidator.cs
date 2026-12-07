using Market.Application.Modules.Suppliers.Common;

namespace Market.Application.Modules.Suppliers.Queries.TaxNumberAvailability;

/// <summary>
/// Polica (#9): a malformed JIB is a bad request (400), not "available". The Angular form never sends one: its
/// async validator runs only after the field's own pattern validator has passed.
/// </summary>
public sealed class CheckTaxNumberAvailabilityQueryValidator : AbstractValidator<CheckTaxNumberAvailabilityQuery>
{
    public CheckTaxNumberAvailabilityQueryValidator()
    {
        RuleFor(x => x.Value)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("JIB je obavezan.")
            .Matches(SupplierFieldsValidator.TaxNumberPattern)
            .WithMessage($"JIB mora imati tačno {SupplierEntity.Constraints.TaxNumberLength} cifara (bez slova i razmaka).");
    }
}
