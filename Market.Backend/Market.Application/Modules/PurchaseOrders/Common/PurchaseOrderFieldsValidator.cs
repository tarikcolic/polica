namespace Market.Application.Modules.PurchaseOrders.Common;

/// <summary>
/// Polica (#12): format rules of a draft (header and lines), shared by the create and update commands through
/// Include(new PurchaseOrderFieldsValidator(timeProvider)). ValidationBehavior runs them before the handler; a failure
/// → 400 with one field error per problem, e.g. "items[1].orderedQuantity".
/// </summary>
/// <remarks>
/// Like every validator in the project it does not read the database: "the supplier is active" and "the medication is
/// active" are checked in the handlers (<see cref="PurchaseOrderRuleChecks.FindDraftProblemsAsync"/>).
/// It does need TimeProvider for "the expected date is not in the past"; that compares the request with today's date,
/// not with stored data. The command validators get TimeProvider through constructor injection (FluentValidation's
/// AddValidatorsFromAssembly registers them in DI) and pass it on.
/// </remarks>
public sealed class PurchaseOrderFieldsValidator : AbstractValidator<IPurchaseOrderFields>
{
    public PurchaseOrderFieldsValidator(TimeProvider timeProvider)
    {
        RuleFor(x => x.SupplierId)
            .GreaterThan(0).WithMessage("Dobavljač je obavezan.");

        // Cascade.Stop: a missing date gets only "obavezan", not also the "past" message.
        // The second rule reads "today" when it runs (a lambda), not once when the validator was created.
        RuleFor(x => x.ExpectedAt)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Očekivani datum isporuke je obavezan.")
            .Must(date => date >= timeProvider.GetToday())
            .WithMessage("Očekivani datum isporuke ne može biti u prošlosti.");

        RuleFor(x => x.Note)
            .MaximumLength(PurchaseOrderEntity.Constraints.NoteMaxLength)
            .WithMessage($"Napomena može imati najviše {PurchaseOrderEntity.Constraints.NoteMaxLength} znakova.");

        // Issue #12: at least one line. NotEmpty also catches "items": null.
        RuleFor(x => x.Items)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Narudžba mora imati bar jednu stavku.")
            .Must(items => items.Count <= PurchaseOrderEntity.Constraints.MaxLines)
            .WithMessage($"Narudžba može imati najviše {PurchaseOrderEntity.Constraints.MaxLines} stavki.");

        // Rules for every line. RuleForEach names the errors "Items[0].MedicationId", "Items[1].OrderedQuantity", ...
        // so the Angular form can put each message under the right row (applyServerErrors).
        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(x => x.MedicationId)
                .GreaterThan(0).WithMessage("Lijek je obavezan.");

            item.RuleFor(x => x.OrderedQuantity)
                .GreaterThan(0).WithMessage("Količina mora biti veća od 0.")
                .LessThanOrEqualTo(PurchaseOrderEntity.Constraints.OrderedQuantityMax)
                .WithMessage($"Količina može biti najviše {PurchaseOrderEntity.Constraints.OrderedQuantityMax}.");
        });

        // Issue #12: no medication twice. A rule over the whole list (one line cannot see the others), which reports
        // the error on the REPEATED line ("Items[2].MedicationId"), not on the first one.
        RuleFor(x => x.Items).Custom((items, context) =>
        {
            if (items is null)
                return; // NotEmpty above already reported it

            var seen = new HashSet<int>();
            for (var i = 0; i < items.Count; i++)
            {
                // HashSet.Add returns false when the Id is already in the set. Id 0 = "no medication" (reported above).
                if (items[i].MedicationId > 0 && !seen.Add(items[i].MedicationId))
                    context.AddFailure($"Items[{i}].MedicationId", "Ovaj lijek je već naveden u drugoj stavci.");
            }
        });
    }
}
