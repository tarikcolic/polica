namespace Market.Application.Modules.Medications.Queries.GetById;

/// <summary>
/// Polica (#10): returns one medication as a DTO, or 404 when it does not exist. Every role may read it.
/// </summary>
public sealed class GetMedicationByIdQueryHandler(IAppDbContext ctx)
    : IRequestHandler<GetMedicationByIdQuery, GetMedicationByIdQueryDto>
{
    public async Task<GetMedicationByIdQueryDto> Handle(GetMedicationByIdQuery request, CancellationToken ct)
    {
        // Projection straight into the DTO; the two names are JOINs in the same SQL query.
        var medication = await ctx.Medications
            .AsNoTracking()
            .Where(x => x.Id == request.Id)
            .Select(x => new GetMedicationByIdQueryDto
            {
                Id = x.Id,
                Name = x.Name,
                AtcCode = x.AtcCode,
                Strength = x.Strength,
                PackSize = x.PackSize,
                IsPrescriptionOnly = x.IsPrescriptionOnly,
                MinStockLevel = x.MinStockLevel,
                ManufacturerId = x.ManufacturerId,
                ManufacturerName = x.Manufacturer.Name,
                DosageFormId = x.DosageFormId,
                DosageFormName = x.DosageForm.Name,
                IsActive = x.IsActive
            })
            .FirstOrDefaultAsync(ct);

        // MarketExceptionHandler maps this exception to 404 "entity.error".
        return medication ?? throw new MarketNotFoundException($"Lijek (ID={request.Id}) nije pronađen.");
    }
}
