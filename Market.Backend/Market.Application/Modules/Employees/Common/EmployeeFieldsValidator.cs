namespace Market.Application.Modules.Employees.Common;

/// <summary>
/// Polica (#8): format rules shared by the create and update commands (see <see cref="IEmployeeFields"/>).
/// Not registered on its own for a command: CreateEmployeeCommandValidator and UpdateEmployeeCommandValidator call
/// Include(new EmployeeFieldsValidator()), and ValidationBehavior runs those two before the handlers.
/// </summary>
/// <remarks>
/// Like every validator in the project, it never reads the database (see ValidationBehavior). Rules that need data
/// (unique email, the pharmacy exists and is active, one active manager per pharmacy) are in the handlers, through
/// <see cref="EmployeeRuleChecks"/>.
/// The role-pharmacy rule IS here, because it only compares two fields of the same request.
/// The messages are in Bosnian: they are shown to the user under the form fields.
/// </remarks>
public sealed class EmployeeFieldsValidator : AbstractValidator<IEmployeeFields>
{
    public EmployeeFieldsValidator()
    {
        // Same rules and messages as the starter's profile (UpdateMeCommandValidator).
        RuleFor(x => x.Firstname)
            .NotEmpty().WithMessage("Ime je obavezno.")
            .MaximumLength(MarketUserEntity.Constraints.FirstnameMaxLength)
            .WithMessage($"Ime može imati najviše {MarketUserEntity.Constraints.FirstnameMaxLength} znakova.");

        RuleFor(x => x.Lastname)
            .NotEmpty().WithMessage("Prezime je obavezno.")
            .MaximumLength(MarketUserEntity.Constraints.LastnameMaxLength)
            .WithMessage($"Prezime može imati najviše {MarketUserEntity.Constraints.LastnameMaxLength} znakova.");

        // Same rule as the starter's ForgotPasswordCommandValidator. Cascade.Stop: one message per field.
        RuleFor(x => x.Email)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Email je obavezan.")
            .MaximumLength(MarketUserEntity.Constraints.EmailMaxLength)
            .WithMessage($"Email može imati najviše {MarketUserEntity.Constraints.EmailMaxLength} znakova.")
            .EmailAddress().WithMessage("Email nije ispravan.");

        // IsInEnum: only 1, 2 or 3. A missing role arrives as 0 (the enum's default), which is not a value of
        // UserRole, so it fails here too.
        RuleFor(x => x.Role)
            .IsInEnum().WithMessage("Uloga je obavezna.");

        // Business rule of #8, part 1 (needs no database): the administrator works across the whole chain...
        RuleFor(x => x.PharmacyId)
            .Null()
            .When(x => x.Role == UserRole.Administrator)
            .WithMessage("Administrator lanca ne pripada nijednoj apoteci.");

        // ...a manager and a pharmacist belong to exactly one pharmacy. Whether that pharmacy exists and is active
        // is part 2, in the handler (EmployeeRuleChecks.FindPharmacyProblemAsync).
        // Cascade.Stop: a missing pharmacy gives one message, not two.
        RuleFor(x => x.PharmacyId)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Apoteka je obavezna za voditelja i farmaceuta.")
            .GreaterThan(0).WithMessage("Apoteka je obavezna za voditelja i farmaceuta.")
            .When(x => x.Role is UserRole.Manager or UserRole.Pharmacist);
    }
}
