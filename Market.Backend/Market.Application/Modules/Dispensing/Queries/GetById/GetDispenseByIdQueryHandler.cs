namespace Market.Application.Modules.Dispensing.Queries.GetById;

/// <summary>
/// Polica (#15): returns one dispense with its rows as a DTO; 404 when it does not exist, 403 when a manager or pharmacist
/// asks for another pharmacy's dispense.
/// </summary>
public sealed class GetDispenseByIdQueryHandler(IAppDbContext ctx, IAppCurrentUser currentUser)
    : IRequestHandler<GetDispenseByIdQuery, GetDispenseByIdQueryDto>
{
    public async Task<GetDispenseByIdQueryDto> Handle(GetDispenseByIdQuery request, CancellationToken ct)
    {
        // One projection: header JOINs (pharmacy, pharmacist) plus the rows with their lot and medication
        // (row → StockItem → Batch → Medication). Nothing is tracked; the entity never leaves this handler.
        var dispense = await ctx.Dispenses
            .AsNoTracking()
            .Where(x => x.Id == request.Id)
            .Select(x => new GetDispenseByIdQueryDto
            {
                Id = x.Id,
                Number = x.Number,
                Type = x.Type,
                PrescriptionNumber = x.PrescriptionNumber,
                DispensedAt = x.DispensedAt,
                PharmacyId = x.PharmacyId,
                PharmacyName = x.Pharmacy.Code + " " + x.Pharmacy.Name,
                PharmacistName = x.Pharmacist.Firstname + " " + x.Pharmacist.Lastname,
                TotalCost = x.Items.Sum(i => i.Quantity * i.UnitCostSnapshot),
                Items = x.Items
                    .OrderBy(i => i.StockItem.Batch.Medication.Name)
                    .ThenBy(i => i.StockItem.Batch.Medication.Strength)
                    .ThenBy(i => i.StockItem.Batch.ExpiryDate)
                    .ThenBy(i => i.Id)
                    .Select(i => new GetDispenseByIdQueryItemDto
                    {
                        Id = i.Id,
                        MedicationId = i.StockItem.Batch.MedicationId,
                        MedicationName = i.StockItem.Batch.Medication.Name,
                        MedicationStrength = i.StockItem.Batch.Medication.Strength,
                        AtcCode = i.StockItem.Batch.Medication.AtcCode,
                        LotNumber = i.StockItem.Batch.LotNumber,
                        ExpiryDate = i.StockItem.Batch.ExpiryDate,
                        Quantity = i.Quantity,
                        UnitCostSnapshot = i.UnitCostSnapshot,
                        LineCost = i.Quantity * i.UnitCostSnapshot
                    })
                    .ToList()
            })
            .FirstOrDefaultAsync(ct)
            ?? throw new MarketNotFoundException($"Izdavanje (ID={request.Id}) nije pronađeno.");

        // Pharmacy scoping (#8): a manager or pharmacist sees only their own pharmacy's dispenses. The dispense has to be
        // read first to know its pharmacy; its data is simply not returned. 403 (not 404), as for purchase orders.
        if (!currentUser.IsAdmin && await currentUser.GetPharmacyIdAsync(ct) != dispense.PharmacyId)
            throw new MarketForbiddenException("Nemate pristup ovom izdavanju.");

        return dispense;
    }
}
