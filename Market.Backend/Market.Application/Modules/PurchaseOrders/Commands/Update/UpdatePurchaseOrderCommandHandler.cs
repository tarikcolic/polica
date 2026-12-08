using Market.Application.Modules.PurchaseOrders.Common;

namespace Market.Application.Modules.PurchaseOrders.Commands.Update;

/// <summary>
/// Polica (#12): saves the changes of a draft purchase order. Runs after <see cref="UpdatePurchaseOrderCommandValidator"/>.
/// </summary>
public sealed class UpdatePurchaseOrderCommandHandler(IAppDbContext ctx, IAppCurrentUser currentUser)
    : IRequestHandler<UpdatePurchaseOrderCommand, Unit>
{
    public async Task<Unit> Handle(UpdatePurchaseOrderCommand request, CancellationToken ct)
    {
        // Manager of the order's own pharmacy only: 403 for anyone else, 404 for an unknown Id.
        var pharmacyId = await currentUser.GetManagerPharmacyIdAsync(ct);
        var order = await ctx.LoadOwnOrderForChangeAsync(request.Id, pharmacyId, ct);

        // Supplier and medications exist and are active (400 with field errors).
        var failures = await ctx.FindDraftProblemsAsync(request, ct);
        if (failures.Count != 0)
            throw new ValidationException(failures);

        // The entity checks "only in Draft" (MarketDomainException → 409 for a sent order, acceptance criterion of
        // #12) and synchronizes the lines. The handler never touches Status or the line list itself.
        order.UpdateDraft(request.SupplierId, request.ExpectedAt!.Value, request.Note, request.ToLines());

        // One transaction: UPDATE of the order, plus DELETE / UPDATE / INSERT of the lines that changed.
        // ModifiedAtUtc of the order is set by DatabaseContext.ApplyAuditAndSoftDelete.
        await ctx.SaveChangesAsync(ct);

        return Unit.Value;
    }
}
