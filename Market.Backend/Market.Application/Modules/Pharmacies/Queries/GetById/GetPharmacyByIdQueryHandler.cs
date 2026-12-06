namespace Market.Application.Modules.Pharmacies.Queries.GetById;

/// <summary>
/// Polica (#7): returns one pharmacy as a DTO, or 404 when it does not exist.
/// </summary>
/// <remarks>
/// Authorization lives HERE, not on the endpoint: the endpoint is open to every logged-in user, because a manager or
/// pharmacist may read their OWN pharmacy (#8). That rule needs the user's PharmacyId, which only the handler can
/// compare with the requested Id. This is the first handler with the pharmacy scoping that every later manager and
/// pharmacist handler uses (IAppCurrentUser.GetPharmacyIdAsync).
/// </remarks>
public sealed class GetPharmacyByIdQueryHandler(IAppDbContext ctx, IAppCurrentUser currentUser)
    : IRequestHandler<GetPharmacyByIdQuery, GetPharmacyByIdQueryDto>
{
    public async Task<GetPharmacyByIdQueryDto> Handle(GetPharmacyByIdQuery request, CancellationToken ct)
    {
        // The administrator sees every pharmacy. Anyone else only their own: PharmacyId is read from the DATABASE
        // for this request (not from the JWT), so an employee moved to another pharmacy sees the new one on their
        // very next request, and loses access to the old one at the same moment.
        // A manager asking for another pharmacy gets 403 (not 404): the pharmacy exists, they may just not see it.
        if (!currentUser.IsAdmin && await currentUser.GetPharmacyIdAsync(ct) != request.Id)
            throw new MarketForbiddenException("Nemate pristup ovoj apoteci.");

        // Projection straight into the DTO; x.City.Name is a JOIN in the same SQL query.
        var pharmacy = await ctx.Pharmacies
            .AsNoTracking()
            .Where(x => x.Id == request.Id)
            .Select(x => new GetPharmacyByIdQueryDto
            {
                Id = x.Id,
                Code = x.Code,
                Name = x.Name,
                Address = x.Address,
                Phone = x.Phone,
                CityId = x.CityId,
                CityName = x.City.Name,
                IsActive = x.IsActive
            })
            .FirstOrDefaultAsync(ct);

        // MarketExceptionHandler maps this exception to 404 "entity.error".
        return pharmacy ?? throw new MarketNotFoundException($"Apoteka (ID={request.Id}) nije pronađena.");
    }
}
