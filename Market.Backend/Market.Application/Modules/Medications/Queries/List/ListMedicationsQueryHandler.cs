using Market.Application.Modules.Medications.Common;

namespace Market.Application.Modules.Medications.Queries.List;

/// <summary>
/// Polica (#10): returns one page of the medication catalog, filtered and sorted.
/// </summary>
/// <remarks>
/// No role check: issue #10 says every role reads the catalog (a pharmacist looks up a medication, a manager orders
/// it). The fallback policy in Market.API still requires a logged-in user. The catalog belongs to the whole chain,
/// so there is no PharmacyId filter either.
/// </remarks>
public sealed class ListMedicationsQueryHandler(IAppDbContext ctx)
    : IRequestHandler<ListMedicationsQuery, PageResult<ListMedicationsQueryDto>>
{
    public async Task<PageResult<ListMedicationsQueryDto>> Handle(ListMedicationsQuery request, CancellationToken ct)
    {
        // Only BUILT here (IQueryable); FromQueryableAsync below runs it. AsNoTracking: read-only.
        // The global query filter (IsDeleted = 0) is applied automatically.
        var query = ctx.Medications.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim();
            var namePart = search.ToLower();
            // ATC codes are stored in uppercase, so the prefix is uppercased too ("n02" → "N02").
            var atcPrefix = MedicationRuleChecks.NormalizeAtcCode(search);

            // Name: LOWER(Name) LIKE '%parac%' (ToLower so the InMemory test database ignores case like SQL Server).
            // ATC:  AtcCode LIKE 'N02%', which can use IX_Medications_AtcCode (a prefix can seek in an index).
            query = query.Where(x => x.Name.ToLower().Contains(namePart) || x.AtcCode.StartsWith(atcPrefix));
        }

        if (request.DosageFormId is not null)
            query = query.Where(x => x.DosageFormId == request.DosageFormId);

        if (request.ManufacturerId is not null)
            query = query.Where(x => x.ManufacturerId == request.ManufacturerId);

        if (request.PrescriptionOnly is not null)
            query = query.Where(x => x.IsPrescriptionOnly == request.PrescriptionOnly);

        if (request.IsActive is not null)
            query = query.Where(x => x.IsActive == request.IsActive);

        // Sorting: the chosen column first, then fixed tie-breakers (name, strength, pack size, Id), so rows with the
        // same name or the same ATC code keep a stable order from page to page.
        var sorted = (request.SortBy, request.SortDescending) switch
        {
            (MedicationSortBy.AtcCode, false) => query.OrderBy(x => x.AtcCode).ThenBy(x => x.Name),
            (MedicationSortBy.AtcCode, true) => query.OrderByDescending(x => x.AtcCode).ThenBy(x => x.Name),
            (_, true) => query.OrderByDescending(x => x.Name),
            _ => query.OrderBy(x => x.Name)
        };

        // Projection: SQL reads only these columns; Manufacturer.Name and DosageForm.Name become INNER JOINs in the
        // same query (no Include, no query per row).
        var projected = sorted
            .ThenBy(x => x.Strength)
            .ThenBy(x => x.PackSize)
            .ThenBy(x => x.Id)
            .Select(x => new ListMedicationsQueryDto
            {
                Id = x.Id,
                Name = x.Name,
                AtcCode = x.AtcCode,
                Strength = x.Strength,
                PackSize = x.PackSize,
                IsPrescriptionOnly = x.IsPrescriptionOnly,
                MinStockLevel = x.MinStockLevel,
                ManufacturerName = x.Manufacturer.Name,
                DosageFormName = x.DosageForm.Name,
                IsActive = x.IsActive
            });

        // Two SQL queries: COUNT(*) for the total, then OFFSET/FETCH for the requested page.
        return await PageResult<ListMedicationsQueryDto>.FromQueryableAsync(projected, request.Paging, ct);
    }
}
