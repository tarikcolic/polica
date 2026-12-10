using Market.Application.Modules.Stock.Common;

namespace Market.Application.Modules.Stock.Queries.LowStock;

/// <summary>
/// Polica (#14): the low stock list: medications whose total NON-EXPIRED quantity in a pharmacy is below MinStockLevel.
/// </summary>
/// <remarks>
/// The query itself is built by <see cref="LowStockRows.BuildLowStockQuery"/> (moved there in #21, so the pharmacy
/// dashboard counts low stock with exactly the same rule; the SQL and the reasons are explained there). This handler
/// adds the scoping and the paging.
/// </remarks>
public sealed class ListLowStockQueryHandler(IAppDbContext ctx, IAppCurrentUser currentUser, TimeProvider timeProvider)
    : IRequestHandler<ListLowStockQuery, PageResult<ListLowStockQueryDto>>
{
    public async Task<PageResult<ListLowStockQueryDto>> Handle(ListLowStockQuery request, CancellationToken ct)
    {
        // Scoping (issue #14): null = whole chain (administrator, no pharmacy chosen).
        var pharmacyId = await currentUser.GetVisiblePharmacyIdAsync(request.PharmacyId, ct);

        var rows = ctx.BuildLowStockQuery(pharmacyId, timeProvider.GetToday(), request.Search);

        // Two SQL queries: COUNT(*) for the total, then the page (OFFSET/FETCH).
        return await PageResult<ListLowStockQueryDto>.FromQueryableAsync(rows, request.Paging, ct);
    }
}
