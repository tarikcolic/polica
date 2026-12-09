namespace Market.Application.Modules.Transfers.Commands.Cancel;

/// <summary>
/// Polica (#18): rejects a non-positive Id with 400 before the database is queried.
/// </summary>
public sealed class CancelStockTransferCommandValidator : AbstractValidator<CancelStockTransferCommand>
{
    public CancelStockTransferCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Id mora biti pozitivan broj.");
    }
}
