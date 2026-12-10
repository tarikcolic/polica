namespace Market.Application.Modules.WriteOffs.Commands.Propose;

/// <summary>
/// Polica (#20): the format rules of a proposal, checked by the MediatR ValidationBehavior BEFORE the handler touches the
/// database. Each failure is a 400 with the field name, so the dialog shows it under its field.
/// </summary>
/// <remarks>
/// The rules that need the database (the stock item and reason exist, enough packs are available, the reason requires a
/// note) are in the handler; WriteOffEntity.Propose is the last guard of all of them.
/// </remarks>
public sealed class ProposeWriteOffCommandValidator : AbstractValidator<ProposeWriteOffCommand>
{
    public ProposeWriteOffCommandValidator()
    {
        RuleFor(x => x.StockItemId).GreaterThan(0).WithMessage("Odaberite seriju.");

        RuleFor(x => x.WriteOffReasonId).GreaterThan(0).WithMessage("Odaberite razlog otpisa.");

        // Issue #20: quantity > 0. The upper limit needs the database: handler.
        RuleFor(x => x.Quantity).GreaterThan(0).WithMessage("Količina mora biti veća od 0.");

        // The length only; whether the note is REQUIRED depends on the reason (database): handler.
        RuleFor(x => x.Note)
            .Must(x => x is null || x.Trim().Length <= WriteOffEntity.Constraints.NoteMaxLength)
            .WithMessage($"Napomena može imati najviše {WriteOffEntity.Constraints.NoteMaxLength} znakova.");
    }
}
