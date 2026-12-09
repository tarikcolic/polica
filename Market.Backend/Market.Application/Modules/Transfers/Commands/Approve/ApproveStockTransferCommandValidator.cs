namespace Market.Application.Modules.Transfers.Commands.Approve;

/// <summary>
/// Polica (#18): rejects a non-positive Id with 400 before the database is queried.
/// </summary>
public sealed class ApproveStockTransferCommandValidator : AbstractValidator<ApproveStockTransferCommand>
{
    public ApproveStockTransferCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Id mora biti pozitivan broj.");
    }
}
