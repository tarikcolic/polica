namespace Market.Application.Modules.Transfers.Commands.Reject;

/// <summary>
/// Polica (#18): issue #18 "rejection note required on reject". A missing or too long note is a 400 with the field name
/// "rejectionNote", so the reject dialog shows it under its text field.
/// </summary>
public sealed class RejectStockTransferCommandValidator : AbstractValidator<RejectStockTransferCommand>
{
    public RejectStockTransferCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Id mora biti pozitivan broj.");

        // Checked on the TRIMMED text, the way the entity stores it.
        RuleFor(x => x.RejectionNote)
            .Must(x => !string.IsNullOrWhiteSpace(x))
            .WithMessage("Napomena o odbijanju je obavezna.")
            .Must(x => x is null || x.Trim().Length <= StockTransferEntity.Constraints.RejectionNoteMaxLength)
            .WithMessage($"Napomena može imati najviše {StockTransferEntity.Constraints.RejectionNoteMaxLength} znakova.");
    }
}
