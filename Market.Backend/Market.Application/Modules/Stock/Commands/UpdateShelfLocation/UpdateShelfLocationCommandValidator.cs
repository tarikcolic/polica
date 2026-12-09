namespace Market.Application.Modules.Stock.Commands.UpdateShelfLocation;

/// <summary>
/// Polica (#14): format rules for <see cref="UpdateShelfLocationCommand"/>, run by the MediatR ValidationBehavior before
/// the handler, so a too long text is a readable 400 under the dialog's field ("shelfLocation").
/// </summary>
public sealed class UpdateShelfLocationCommandValidator : AbstractValidator<UpdateShelfLocationCommand>
{
    public UpdateShelfLocationCommandValidator()
    {
        RuleFor(x => x.StockItemId).GreaterThan(0).WithMessage("Id mora biti pozitivan broj.");

        // The length is checked on the TRIMMED text, because that is what StockItemEntity.SetShelfLocation stores:
        // "  Regal B3  " is 8 characters, not 12. The limit is the entity's constant, the same one the EF column uses.
        RuleFor(x => x.ShelfLocation)
            .Must(x => x is null || x.Trim().Length <= StockItemEntity.Constraints.ShelfLocationMaxLength)
            .WithMessage($"Lokacija na polici može imati najviše {StockItemEntity.Constraints.ShelfLocationMaxLength} znakova.");
    }
}
