namespace Market.Application.Modules.Suppliers.Common;

/// <summary>
/// Polica (#9): format rules shared by the create and update commands (see <see cref="ISupplierFields"/>).
/// CreateSupplierCommandValidator and UpdateSupplierCommandValidator call Include(new SupplierFieldsValidator()),
/// and ValidationBehavior runs them before the handlers. A failure → 400 with one field error per property.
/// </summary>
/// <remarks>
/// Like every validator in the project, it never reads the database (see ValidationBehavior): "the JIB is unique"
/// and "the city exists" are checked in the handlers (<see cref="SupplierRuleChecks"/>), which throw the same
/// FluentValidation ValidationException with a field error, so for the client both look the same.
/// </remarks>
public sealed class SupplierFieldsValidator : AbstractValidator<ISupplierFields>
{
    /// <summary>
    /// Exactly 13 digits and nothing else, e.g. "4200000000012". ^ and $ anchor the whole value, so letters, spaces
    /// or a 12/14-digit number all fail. The same pattern is in the Angular form (supplier-constraints.ts).
    /// </summary>
    public const string TaxNumberPattern = "^[0-9]{13}$";

    /// <summary>Digits, spaces and + - / ( ), the same rule as the pharmacy phone (#7).</summary>
    public const string PhonePattern = @"^[0-9+()/ -]+$";

    public SupplierFieldsValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Naziv je obavezan.")
            .MaximumLength(SupplierEntity.Constraints.NameMaxLength)
            .WithMessage($"Naziv može imati najviše {SupplierEntity.Constraints.NameMaxLength} znakova.");

        // Cascade.Stop: an empty JIB gets one message ("obavezan"), not also the pattern message.
        RuleFor(x => x.TaxNumber)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("JIB je obavezan.")
            .Matches(TaxNumberPattern)
            .WithMessage($"JIB mora imati tačno {SupplierEntity.Constraints.TaxNumberLength} cifara (bez slova i razmaka).");

        // Same rule and messages as the user email (#8, EmployeeFieldsValidator).
        RuleFor(x => x.Email)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Email je obavezan.")
            .MaximumLength(SupplierEntity.Constraints.EmailMaxLength)
            .WithMessage($"Email može imati najviše {SupplierEntity.Constraints.EmailMaxLength} znakova.")
            .EmailAddress().WithMessage("Email nije ispravan.");

        RuleFor(x => x.Phone)
            .NotEmpty().WithMessage("Telefon je obavezan.")
            .MaximumLength(SupplierEntity.Constraints.PhoneMaxLength)
            .WithMessage($"Telefon može imati najviše {SupplierEntity.Constraints.PhoneMaxLength} znakova.")
            .Matches(PhonePattern)
            .WithMessage("Telefon može sadržavati samo cifre, razmake i znakove + - / ( ).");

        RuleFor(x => x.Address)
            .NotEmpty().WithMessage("Adresa je obavezna.")
            .MaximumLength(SupplierEntity.Constraints.AddressMaxLength)
            .WithMessage($"Adresa može imati najviše {SupplierEntity.Constraints.AddressMaxLength} znakova.");

        // Only "a city was chosen" here; whether that city exists is a database question (handler).
        RuleFor(x => x.CityId)
            .GreaterThan(0).WithMessage("Grad je obavezan.");
    }
}
