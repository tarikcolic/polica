namespace Market.Application.Modules.Transfers.Commands.Receive;

/// <summary>
/// Polica (#19): rejects a non-positive Id with 400 before the database is queried.
/// </summary>
public sealed class ReceiveStockTransferCommandValidator : AbstractValidator<ReceiveStockTransferCommand>
{
    public ReceiveStockTransferCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Id mora biti pozitivan broj.");
    }
}
