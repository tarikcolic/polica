namespace Market.Application.Modules.WriteOffs.Commands.Reject;

/// <summary>
/// Polica (#20): "rejection needs a note". A missing or too long note is a 400 with the field name "rejectionNote", so
/// the reject dialog shows it under its text field.
/// </summary>
public sealed class RejectWriteOffCommandValidator : AbstractValidator<RejectWriteOffCommand>
{
    public RejectWriteOffCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Id mora biti pozitivan broj.");

        // Checked on the TRIMMED text, the way the entity stores it ("   " is empty).
        RuleFor(x => x.RejectionNote)
            .Must(x => !string.IsNullOrWhiteSpace(x))
            .WithMessage("Napomena o odbijanju je obavezna.")
            .Must(x => x is null || x.Trim().Length <= WriteOffEntity.Constraints.RejectionNoteMaxLength)
            .WithMessage($"Napomena može imati najviše {WriteOffEntity.Constraints.RejectionNoteMaxLength} znakova.");
    }
}
