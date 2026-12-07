namespace Market.Application.Modules.Suppliers.Commands.SetActive;

/// <summary>
/// Polica (#9): sets SupplierEntity.IsActive. An inactive supplier keeps all its data, but the lookup
/// (GetSuppliersLookupQuery) no longer offers it in the purchase order form.
/// </summary>
public sealed class SetSupplierActiveCommandHandler(IAppDbContext ctx, IAppCurrentUser currentUser)
    : IRequestHandler<SetSupplierActiveCommand, Unit>
{
    public async Task<Unit> Handle(SetSupplierActiveCommand request, CancellationToken ct)
    {
        // Defense in depth, as in CreateSupplierCommandHandler.
        if (!currentUser.IsAdmin)
            throw new MarketForbiddenException("Samo administrator može aktivirati i deaktivirati dobavljače.");

        var supplier = await ctx.Suppliers
            .FirstOrDefaultAsync(x => x.Id == request.Id, ct)
            ?? throw new MarketNotFoundException($"Dobavljač (ID={request.Id}) nije pronađen.");

        // Already in the requested state (double click, two admins at once) → nothing to do, not an error.
        if (supplier.IsActive == request.IsActive)
            return Unit.Value;

        // Deferred rule from issue #9, added in #12 together with PurchaseOrder: when request.IsActive is false,
        // deactivation is blocked while the supplier has a purchase order in status Sent or PartiallyReceived
        // (goods are still expected from it), with a MarketBusinessRuleException (409). Until purchase orders exist
        // there is nothing to check.

        supplier.IsActive = request.IsActive;

        // ModifiedAtUtc is set by DatabaseContext.ApplyAuditAndSoftDelete.
        await ctx.SaveChangesAsync(ct);

        return Unit.Value;
    }
}
