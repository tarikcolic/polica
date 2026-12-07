namespace Market.Application.Modules.Suppliers.Queries.List;

/// <summary>
/// Polica (#9): returns one page of suppliers, sorted by name, filtered by search text, city and active state.
/// </summary>
/// <remarks>
/// Readable by the administrator AND a manager: a manager orders from suppliers (#12) and may need their contact data.
/// Suppliers belong to the whole chain, not to one pharmacy, so there is no PharmacyId filter here.
/// </remarks>
public sealed class ListSuppliersQueryHandler(IAppDbContext ctx, IAppCurrentUser currentUser)
    : IRequestHandler<ListSuppliersQuery, PageResult<ListSuppliersQueryDto>>
{
    public async Task<PageResult<ListSuppliersQueryDto>> Handle(ListSuppliersQuery request, CancellationToken ct)
    {
        // Defense in depth: the endpoint has the "AdminOrManager" policy; a pharmacist gets 403 here too.
        if (!currentUser.IsAdmin && !currentUser.IsManager)
            throw new MarketForbiddenException("Nemate pristup dobavljačima.");

        // Only BUILT here (IQueryable); FromQueryableAsync below runs it. AsNoTracking: read-only.
        // The global query filter (IsDeleted = 0) is applied automatically.
        var query = ctx.Suppliers.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim();
            // LIKE '%search%' on both columns, so part of a JIB ("4200") finds it too.
            query = query.Where(x => x.Name.Contains(search) || x.TaxNumber.Contains(search));
        }

        if (request.CityId is not null)
            query = query.Where(x => x.CityId == request.CityId);

        if (request.IsActive is not null)
            query = query.Where(x => x.IsActive == request.IsActive);

        // Sorted by name; ThenBy(Id) keeps the order stable between pages. The projection reads only these columns,
        // and x.City.Name is an INNER JOIN on Cities in the same SQL query (no Include, no query per row).
        var projected = query
            .OrderBy(x => x.Name)
            .ThenBy(x => x.Id)
            .Select(x => new ListSuppliersQueryDto
            {
                Id = x.Id,
                Name = x.Name,
                TaxNumber = x.TaxNumber,
                Email = x.Email,
                Phone = x.Phone,
                CityName = x.City.Name,
                IsActive = x.IsActive
            });

        // Two SQL queries: COUNT(*) for the total, then OFFSET/FETCH for the requested page.
        return await PageResult<ListSuppliersQueryDto>.FromQueryableAsync(projected, request.Paging, ct);
    }
}
