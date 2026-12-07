using Market.Application.Modules.Medications.Common;

namespace Market.Application.Modules.Medications.Queries.Search;

/// <summary>
/// Polica (#10): the first <c>Limit</c> ACTIVE medications whose name contains the text or whose ATC code starts with it.
/// </summary>
/// <remarks>
/// "WHERE IsActive = 1" is issue #10's rule "inactive medications are not offered in PO lines": every autocomplete
/// that adds a medication to a new document uses this one query, so the rule lives in one place (like the pharmacy and
/// supplier lookups in #7 and #9). Every role may call it (the pharmacist dispenses, the manager orders).
/// </remarks>
public sealed class SearchMedicationsQueryHandler(IAppDbContext ctx)
    : IRequestHandler<SearchMedicationsQuery, List<MedicationSearchResultDto>>
{
    public async Task<List<MedicationSearchResultDto>> Handle(SearchMedicationsQuery request, CancellationToken ct)
    {
        var namePart = request.Q.Trim().ToLower();
        var atcPrefix = MedicationRuleChecks.NormalizeAtcCode(request.Q);

        // Same matching rule as ListMedicationsQueryHandler. Take(limit) becomes TOP(@limit) in SQL, so the database
        // returns only as many rows as the dropdown shows.
        return await ctx.Medications
            .AsNoTracking()
            .Where(x => x.IsActive)
            .Where(x => x.Name.ToLower().Contains(namePart) || x.AtcCode.StartsWith(atcPrefix))
            .OrderBy(x => x.Name)
            .ThenBy(x => x.Strength)
            .ThenBy(x => x.Id)
            .Take(request.Limit)
            .Select(x => new MedicationSearchResultDto
            {
                Id = x.Id,
                Name = x.Name,
                Strength = x.Strength,
                AtcCode = x.AtcCode
            })
            .ToListAsync(ct);
    }
}
