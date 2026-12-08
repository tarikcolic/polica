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

        // Polica (#12): deferred rule from issue #9. Deactivation is blocked while the supplier has a purchase order in
        // status Sent or PartiallyReceived: goods are still expected from it, and #13 must be able to receive them.
        // Drafts do not block it: a draft to an inactive supplier simply cannot be sent (SendPurchaseOrderCommandHandler)
        // until the manager picks another supplier. Activation is never blocked.
        if (!request.IsActive)
        {
            // One query for the numbers of the open orders (normally none), served by the index (SupplierId, Status).
            var openOrders = await ctx.PurchaseOrders
                .Where(x => x.SupplierId == supplier.Id &&
                            (x.Status == PurchaseOrderStatus.Sent || x.Status == PurchaseOrderStatus.PartiallyReceived))
                .Select(x => x.Number)
                .ToListAsync(ct);

            if (openOrders.Count != 0)
            {
                // 409 with the order numbers, so the administrator knows which orders to close or cancel first.
                throw new MarketBusinessRuleException("supplier.deactivate.openPurchaseOrders",
                    $"Dobavljač {supplier.Name} se ne može deaktivirati dok ima otvorene narudžbe " +
                    $"({string.Join(", ", openOrders)}). Narudžbe moraju biti zaprimljene ili otkazane.");
            }
        }

        supplier.IsActive = request.IsActive;

        // ModifiedAtUtc is set by DatabaseContext.ApplyAuditAndSoftDelete.
        await ctx.SaveChangesAsync(ct);

        return Unit.Value;
    }
}
