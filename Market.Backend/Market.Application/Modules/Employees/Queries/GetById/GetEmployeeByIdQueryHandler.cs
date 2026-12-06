namespace Market.Application.Modules.Employees.Queries.GetById;

/// <summary>
/// Polica (#8): returns one employee as a DTO, or 404 when the user does not exist.
/// </summary>
public sealed class GetEmployeeByIdQueryHandler(IAppDbContext ctx, IAppCurrentUser currentUser)
    : IRequestHandler<GetEmployeeByIdQuery, GetEmployeeByIdQueryDto>
{
    public async Task<GetEmployeeByIdQueryDto> Handle(GetEmployeeByIdQuery request, CancellationToken ct)
    {
        // Defense in depth: the controller has the "Admin" policy too. (Everyone reads their OWN data through
        // GET api/auth/me, not here.)
        if (!currentUser.IsAdmin)
            throw new MarketForbiddenException("Samo administrator može pregledati zaposlene.");

        // Projection straight into the DTO; x.Pharmacy is a LEFT JOIN in the same SQL query.
        var employee = await ctx.Users
            .AsNoTracking()
            .Where(x => x.Id == request.Id)
            .Select(x => new GetEmployeeByIdQueryDto
            {
                Id = x.Id,
                Firstname = x.Firstname,
                Lastname = x.Lastname,
                Email = x.Email,
                // Same CASE WHEN as in ListEmployeesQueryHandler.
                Role = x.IsAdmin ? UserRole.Administrator
                    : x.IsManager ? UserRole.Manager
                    : UserRole.Pharmacist,
                PharmacyId = x.PharmacyId,
                PharmacyCode = x.Pharmacy != null ? x.Pharmacy.Code : null,
                PharmacyName = x.Pharmacy != null ? x.Pharmacy.Name : null,
                PharmacyIsActive = x.Pharmacy != null ? (bool?)x.Pharmacy.IsActive : null,
                IsActive = x.IsEnabled
            })
            .FirstOrDefaultAsync(ct);

        // MarketExceptionHandler maps this exception to 404 "entity.error".
        return employee ?? throw new MarketNotFoundException($"Zaposleni (ID={request.Id}) nije pronađen.");
    }
}
