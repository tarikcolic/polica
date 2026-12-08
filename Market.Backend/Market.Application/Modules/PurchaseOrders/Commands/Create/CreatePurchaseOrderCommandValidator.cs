using Market.Application.Modules.PurchaseOrders.Common;

namespace Market.Application.Modules.PurchaseOrders.Commands.Create;

/// <summary>
/// Polica (#12): format rules for <see cref="CreatePurchaseOrderCommand"/>, all shared with the update command
/// (PurchaseOrderFieldsValidator). TimeProvider comes from DI and is passed on for the "not in the past" rule.
/// </summary>
public sealed class CreatePurchaseOrderCommandValidator : AbstractValidator<CreatePurchaseOrderCommand>
{
    public CreatePurchaseOrderCommandValidator(TimeProvider timeProvider)
    {
        Include(new PurchaseOrderFieldsValidator(timeProvider));
    }
}
