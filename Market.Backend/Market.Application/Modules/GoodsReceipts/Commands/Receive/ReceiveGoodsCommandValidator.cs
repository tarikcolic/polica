namespace Market.Application.Modules.GoodsReceipts.Commands.Receive;

/// <summary>
/// Polica (#13): format and date rules of a goods receipt. ValidationBehavior runs it before the handler; a failure →
/// 400 with field errors such as "rows[1].expiryDate", which the Angular form puts under that row's field.
/// </summary>
/// <remarks>
/// Rules that need data are in the handler: the minimum shelf life (a value from Settings), over-delivery (what was
/// already received), and an existing batch (its stored dates, recalled or not). TimeProvider is injected for "today"
/// (Sarajevo), like the purchase order validator in #12.
/// </remarks>
public sealed class ReceiveGoodsCommandValidator : AbstractValidator<ReceiveGoodsCommand>
{
    public ReceiveGoodsCommandValidator(TimeProvider timeProvider)
    {
        RuleFor(x => x.PurchaseOrderId).GreaterThan(0).WithMessage("Id narudžbe mora biti pozitivan broj.");

        RuleFor(x => x.DeliveryNoteNumber)
            .NotEmpty().WithMessage("Broj otpremnice je obavezan.")
            .MaximumLength(GoodsReceiptItemEntity.Constraints.DeliveryNoteNumberMaxLength)
            .WithMessage($"Broj otpremnice može imati najviše {GoodsReceiptItemEntity.Constraints.DeliveryNoteNumberMaxLength} znakova.");

        RuleFor(x => x.Rows)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Prijem mora imati bar jednu seriju.")
            .Must(rows => rows.Count <= PurchaseOrderEntity.Constraints.MaxLines)
            .WithMessage($"Prijem može imati najviše {PurchaseOrderEntity.Constraints.MaxLines} redova.");

        // One set of rules per row; errors are named "Rows[0].LotNumber", "Rows[1].ExpiryDate", ...
        RuleForEach(x => x.Rows).ChildRules(row =>
        {
            row.RuleFor(x => x.PurchaseOrderItemId)
                .GreaterThan(0).WithMessage("Stavka narudžbe je obavezna.");

            row.RuleFor(x => x.LotNumber)
                .NotEmpty().WithMessage("Broj serije je obavezan.")
                .MaximumLength(BatchEntity.Constraints.LotNumberMaxLength)
                .WithMessage($"Broj serije može imati najviše {BatchEntity.Constraints.LotNumberMaxLength} znakova.");

            // Issue #13: ManufactureDate <= today (a batch cannot be produced in the future).
            row.RuleFor(x => x.ManufactureDate)
                .Cascade(CascadeMode.Stop)
                .NotNull().WithMessage("Datum proizvodnje je obavezan.")
                .Must(date => date <= timeProvider.GetToday())
                .WithMessage("Datum proizvodnje ne može biti u budućnosti.");

            // Issue #13: ExpiryDate > ManufactureDate. A CROSS-FIELD rule (it compares two fields of the same row);
            // reported on ExpiryDate, the field the user has to correct. The minimum shelf life is checked in the
            // handler, because its number comes from the database (Settings).
            row.RuleFor(x => x.ExpiryDate)
                .Cascade(CascadeMode.Stop)
                .NotNull().WithMessage("Rok trajanja je obavezan.")
                .GreaterThan(x => x.ManufactureDate)
                .When(x => x.ManufactureDate is not null)
                .WithMessage("Rok trajanja mora biti nakon datuma proizvodnje.");

            row.RuleFor(x => x.Quantity)
                .GreaterThan(0).WithMessage("Količina mora biti veća od 0.")
                .LessThanOrEqualTo(PurchaseOrderEntity.Constraints.OrderedQuantityMax)
                .WithMessage($"Količina može biti najviše {PurchaseOrderEntity.Constraints.OrderedQuantityMax}.");

            // Issue #13: UnitCost > 0, in KM. PrecisionScale(18, 4, true): fits the decimal(18,4) column (at most 4
            // decimals; "true" ignores trailing zeros, so 2.5000 counts as 2.5).
            row.RuleFor(x => x.UnitCost)
                .GreaterThan(0).WithMessage("Nabavna cijena mora biti veća od 0.")
                .LessThanOrEqualTo(GoodsReceiptItemEntity.Constraints.UnitCostMax)
                .WithMessage($"Nabavna cijena može biti najviše {GoodsReceiptItemEntity.Constraints.UnitCostMax:0} KM.")
                .PrecisionScale(18, 4, true).WithMessage("Nabavna cijena može imati najviše 4 decimale.");
        });

        // The same lot may appear only once per order line in one receipt: two rows of one lot would be one batch with
        // two prices. Reported on the REPEATED row's lot number.
        RuleFor(x => x.Rows).Custom((rows, context) =>
        {
            if (rows is null)
                return;

            var seen = new HashSet<(int, string)>();
            for (var i = 0; i < rows.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(rows[i].LotNumber))
                    continue; // reported above

                var key = (rows[i].PurchaseOrderItemId, BatchEntity.NormalizeLotNumber(rows[i].LotNumber));
                if (!seen.Add(key))
                    context.AddFailure($"Rows[{i}].LotNumber", "Ova serija je već upisana za istu stavku; spojite količine u jedan red.");
            }
        });
    }
}
