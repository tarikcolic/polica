namespace Market.Application.Modules.Suppliers.Queries.Lookup;

/// <summary>
/// Polica (#9): returns the active suppliers, sorted by name, as dropdown options.
/// </summary>
public sealed class GetSuppliersLookupQueryHandler(IAppDbContext ctx, IAppCurrentUser currentUser)
    : IRequestHandler<GetSuppliersLookupQuery, List<SupplierLookupQueryDto>>
{
    public async Task<List<SupplierLookupQueryDto>> Handle(GetSuppliersLookupQuery request, CancellationToken ct)
    {
        // The purchase order form (#12) is the manager's; the administrator sees everything.
        if (!currentUser.IsAdmin && !currentUser.IsManager)
            throw new MarketForbiddenException("Nemate pristup dobavljačima.");

        // WHERE IsActive = 1 is the "inactive supplier is not offered in the PO form" rule of #9.
        // (IsDeleted = 0 is added by the global query filter.)
        return await ctx.Suppliers
            .AsNoTracking()
            .Where(x => x.IsActive)
            .OrderBy(x => x.Name)
            .Select(x => new SupplierLookupQueryDto
            {
                Id = x.Id,
                Name = x.Name,
                TaxNumber = x.TaxNumber
            })
            .ToListAsync(ct);
    }
}
