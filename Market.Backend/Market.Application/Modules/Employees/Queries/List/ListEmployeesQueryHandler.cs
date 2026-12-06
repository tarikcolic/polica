namespace Market.Application.Modules.Employees.Queries.List;

/// <summary>
/// Polica (#8): returns one page of employees, sorted by last name and first name, with the optional filters.
/// </summary>
public sealed class ListEmployeesQueryHandler(IAppDbContext ctx, IAppCurrentUser currentUser)
    : IRequestHandler<ListEmployeesQuery, PageResult<ListEmployeesQueryDto>>
{
    public async Task<PageResult<ListEmployeesQueryDto>> Handle(ListEmployeesQuery request, CancellationToken ct)
    {
        // Defense in depth: the controller has the "Admin" policy too.
        if (!currentUser.IsAdmin)
            throw new MarketForbiddenException("Samo administrator može pregledati zaposlene.");

        // Only BUILT here (IQueryable); FromQueryableAsync at the end runs it. AsNoTracking: read-only.
        // The global query filter (IsDeleted = 0) is added automatically.
        var query = ctx.Users.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim();
            // LIKE '%search%'; the concatenation lets "Amra Hod" find the first and last name together.
            // Case-insensitive on SQL Server thanks to its default collation.
            query = query.Where(x =>
                x.Firstname.Contains(search) ||
                x.Lastname.Contains(search) ||
                (x.Firstname + " " + x.Lastname).Contains(search) ||
                x.Email.Contains(search));
        }

        // Role filter on the starter flags. The conditions match the Role projection below exactly
        // (IsAdmin first, then IsManager, everything else is a pharmacist), so a filtered row always shows that role.
        query = request.Role switch
        {
            UserRole.Administrator => query.Where(x => x.IsAdmin),
            UserRole.Manager => query.Where(x => !x.IsAdmin && x.IsManager),
            UserRole.Pharmacist => query.Where(x => !x.IsAdmin && !x.IsManager),
            _ => query // null (or an unknown number): no role filter
        };

        if (request.PharmacyId is not null)
            query = query.Where(x => x.PharmacyId == request.PharmacyId);

        if (request.IsActive is not null)
            query = query.Where(x => x.IsEnabled == request.IsActive);

        // Projection: SQL reads only these columns, never PasswordHash. x.Pharmacy!.Code is a LEFT JOIN on Pharmacies
        // in the same query (PharmacyId is nullable, so EF uses LEFT, not INNER: administrators stay in the list).
        // The role ternaries become one CASE WHEN ... in SQL (MarketUserEntity.Role itself is not a column, so it
        // cannot be used inside a query).
        var projected = query
            .OrderBy(x => x.Lastname)
            .ThenBy(x => x.Firstname)
            .ThenBy(x => x.Id) // stable order between pages when two employees have the same name
            .Select(x => new ListEmployeesQueryDto
            {
                Id = x.Id,
                Firstname = x.Firstname,
                Lastname = x.Lastname,
                Email = x.Email,
                Role = x.IsAdmin ? UserRole.Administrator
                    : x.IsManager ? UserRole.Manager
                    : UserRole.Pharmacist,
                PharmacyId = x.PharmacyId,
                PharmacyCode = x.Pharmacy != null ? x.Pharmacy.Code : null,
                PharmacyName = x.Pharmacy != null ? x.Pharmacy.Name : null,
                IsActive = x.IsEnabled
            });

        // Two SQL queries: COUNT(*) for the total, then OFFSET/FETCH for the requested page.
        return await PageResult<ListEmployeesQueryDto>.FromQueryableAsync(projected, request.Paging, ct);
    }
}
