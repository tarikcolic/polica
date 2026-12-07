namespace Market.Application.Modules.Suppliers.Queries.GetById;

/// <summary>
/// Polica (#9): returns one supplier as a DTO, or 404 when it does not exist.
/// </summary>
public sealed class GetSupplierByIdQueryHandler(IAppDbContext ctx, IAppCurrentUser currentUser)
    : IRequestHandler<GetSupplierByIdQuery, GetSupplierByIdQueryDto>
{
    public async Task<GetSupplierByIdQueryDto> Handle(GetSupplierByIdQuery request, CancellationToken ct)
    {
        // Administrator or manager (the endpoint has the "AdminOrManager" policy too).
        if (!currentUser.IsAdmin && !currentUser.IsManager)
            throw new MarketForbiddenException("Nemate pristup dobavljačima.");

        // Projection straight into the DTO; x.City.Name is a JOIN in the same SQL query.
        var supplier = await ctx.Suppliers
            .AsNoTracking()
            .Where(x => x.Id == request.Id)
            .Select(x => new GetSupplierByIdQueryDto
            {
                Id = x.Id,
                Name = x.Name,
                TaxNumber = x.TaxNumber,
                Email = x.Email,
                Phone = x.Phone,
                Address = x.Address,
                CityId = x.CityId,
                CityName = x.City.Name,
                IsActive = x.IsActive
            })
            .FirstOrDefaultAsync(ct);

        // MarketExceptionHandler maps this exception to 404 "entity.error".
        return supplier ?? throw new MarketNotFoundException($"Dobavljač (ID={request.Id}) nije pronađen.");
    }
}
