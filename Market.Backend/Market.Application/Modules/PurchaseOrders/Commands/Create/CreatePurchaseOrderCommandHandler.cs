using Market.Application.Modules.PurchaseOrders.Common;

namespace Market.Application.Modules.PurchaseOrders.Commands.Create;

/// <summary>
/// Polica (#12): creates a draft purchase order. Runs after <see cref="CreatePurchaseOrderCommandValidator"/>
/// has accepted the format. Step 1 of the main flow (#3), together with SendPurchaseOrderCommand.
/// </summary>
public sealed class CreatePurchaseOrderCommandHandler(
    IAppDbContext ctx,
    IAppCurrentUser currentUser,
    IPurchaseOrderNumberGenerator numberGenerator,
    TimeProvider timeProvider)
    : IRequestHandler<CreatePurchaseOrderCommand, int>
{
    public async Task<int> Handle(CreatePurchaseOrderCommand request, CancellationToken ct)
    {
        // Only a manager, and the order always goes to the manager's OWN pharmacy (403 otherwise).
        var pharmacyId = await currentUser.GetManagerPharmacyIdAsync(ct);
        var userId = currentUser.UserId
            ?? throw new MarketUnauthorizedException("Korisnik nije prijavljen.");

        // Supplier and medications exist and are active (400 with field errors, all of them at once).
        var failures = await ctx.FindDraftProblemsAsync(request, ct);
        if (failures.Count != 0)
            throw new ValidationException(failures);

        // The number: next value of the SQL sequence + the current year in Sarajevo → "PO-2026-00042".
        // Taken only after the checks above, so a rejected request does not use up a number.
        var sequenceValue = await numberGenerator.GetNextValueAsync(ct);
        var number = PurchaseOrderEntity.FormatNumber(timeProvider.GetToday().Year, sequenceValue);

        // The entity creates itself in status Draft and builds its lines (CreateDraft also re-checks the line rules).
        // ExpectedAt!.Value: the validator guarantees it is not null.
        var order = PurchaseOrderEntity.CreateDraft(
            number,
            pharmacyId,
            userId,
            request.SupplierId,
            request.ExpectedAt!.Value,
            request.Note,
            request.ToLines());

        // One INSERT for the order and one per line, in one transaction (one SaveChangesAsync).
        // CreatedAtUtc and IsDeleted are set by DatabaseContext.ApplyAuditAndSoftDelete.
        ctx.PurchaseOrders.Add(order);
        await ctx.SaveChangesAsync(ct);

        return order.Id;
    }
}
