namespace Market.Application.Modules.Transfers.Commands.Request;

/// <summary>
/// Polica (#18): the format rules of a transfer request, checked by the MediatR ValidationBehavior BEFORE the handler
/// touches the database. Each failure is a 400 with the field name, so the stepper shows it under its field.
/// </summary>
/// <remarks>
/// The rules that need the database (the batch exists and is usable, enough packs are available, the destination is
/// active and not the source) are in the handler; the entity (StockTransferEntity.Request) is the last guard of all of
/// them.
/// </remarks>
public sealed class RequestStockTransferCommandValidator : AbstractValidator<RequestStockTransferCommand>
{
    public RequestStockTransferCommandValidator()
    {
        RuleFor(x => x.StockItemId).GreaterThan(0).WithMessage("Odaberite seriju.");

        RuleFor(x => x.ToPharmacyId).GreaterThan(0).WithMessage("Odaberite odredišnu apoteku.");

        // Issue #18: quantity > 0. The upper limit (available packs) needs the database: handler.
        RuleFor(x => x.Quantity).GreaterThan(0).WithMessage("Količina mora biti veća od 0.");

        // Issue #18: reason required. Checked on the TRIMMED text, the way the entity stores it ("   " is empty).
        RuleFor(x => x.Reason)
            .Must(x => !string.IsNullOrWhiteSpace(x))
            .WithMessage("Razlog transfera je obavezan.")
            .Must(x => x is null || x.Trim().Length <= StockTransferEntity.Constraints.ReasonMaxLength)
            .WithMessage($"Razlog može imati najviše {StockTransferEntity.Constraints.ReasonMaxLength} znakova.");
    }
}
