namespace Market.Application.Modules.PurchaseOrders.Commands.Send;

/// <summary>
/// Polica (#12): rejects a non-positive Id with 400 before the database is queried.
/// </summary>
public sealed class SendPurchaseOrderCommandValidator : AbstractValidator<SendPurchaseOrderCommand>
{
    public SendPurchaseOrderCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Id mora biti pozitivan broj.");
    }
}
