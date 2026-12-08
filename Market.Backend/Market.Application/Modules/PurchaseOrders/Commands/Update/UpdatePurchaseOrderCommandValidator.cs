using Market.Application.Modules.PurchaseOrders.Common;

namespace Market.Application.Modules.PurchaseOrders.Commands.Update;

/// <summary>
/// Polica (#12): format rules for <see cref="UpdatePurchaseOrderCommand"/>: the shared draft rules plus a valid Id.
/// </summary>
public sealed class UpdatePurchaseOrderCommandValidator : AbstractValidator<UpdatePurchaseOrderCommand>
{
    public UpdatePurchaseOrderCommandValidator(TimeProvider timeProvider)
    {
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Id mora biti pozitivan broj.");

        Include(new PurchaseOrderFieldsValidator(timeProvider));
    }
}
