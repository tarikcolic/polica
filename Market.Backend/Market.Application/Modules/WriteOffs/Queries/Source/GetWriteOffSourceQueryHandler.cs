using Market.Application.Modules.Stock.Common;
using Market.Application.Modules.WriteOffs.Common;

namespace Market.Application.Modules.WriteOffs.Queries.Source;

/// <summary>
/// Polica (#20): reads the batch for the propose dialog. 404 when the stock item does not exist, 403 when it belongs to
/// another pharmacy (the same rule as the proposal itself), so the dialog can never show another pharmacy's stock.
/// </summary>
/// <remarks>
/// The available quantity is computed with the same function as the proposal (WriteOffEntity.AvailableQuantity), so the
/// form's maximum and the server's rule always agree.
/// </remarks>
public sealed class GetWriteOffSourceQueryHandler(
    IAppDbContext ctx,
    IAppCurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<GetWriteOffSourceQuery, GetWriteOffSourceQueryDto>
{
    public async Task<GetWriteOffSourceQueryDto> Handle(GetWriteOffSourceQuery request, CancellationToken ct)
    {
        // Pharmacist or manager (the "PharmacyStaff" policy, checked again here), with their pharmacy from the database.
        var pharmacyId = await currentUser.GetStockStaffPharmacyIdAsync(ct);

        // One SQL query: stock item → pharmacy and batch → medication, projected (no tracking needed).
        var source = await ctx.StockItems
            .AsNoTracking()
            .Where(x => x.Id == request.StockItemId)
            .Select(x => new
            {
                x.Id,
                x.PharmacyId,
                PharmacyName = x.Pharmacy.Code + " " + x.Pharmacy.Name,
                MedicationName = x.Batch.Medication.Name,
                MedicationStrength = x.Batch.Medication.Strength,
                x.Batch.LotNumber,
                x.Batch.ExpiryDate,
                x.Batch.IsRecalled,
                x.Quantity,
                x.AverageUnitCost
            })
            .FirstOrDefaultAsync(ct)
            ?? throw new MarketNotFoundException($"Stavka zalihe (ID={request.StockItemId}) nije pronađena.");

        if (source.PharmacyId != pharmacyId)
            throw new MarketForbiddenException("Serija nije na zalihi vaše apoteke.");

        var pendingQuantity = await ctx.GetPendingWriteOffQuantityAsync(source.Id, ct);

        return new GetWriteOffSourceQueryDto
        {
            StockItemId = source.Id,
            PharmacyId = source.PharmacyId,
            PharmacyName = source.PharmacyName,
            MedicationName = source.MedicationName,
            MedicationStrength = source.MedicationStrength,
            LotNumber = source.LotNumber,
            ExpiryDate = source.ExpiryDate,
            DaysLeft = ExpiryAlertRules.DaysLeft(source.ExpiryDate, timeProvider.GetToday()),
            IsRecalled = source.IsRecalled,
            Quantity = source.Quantity,
            PendingWriteOffQuantity = pendingQuantity,
            AvailableQuantity = WriteOffEntity.AvailableQuantity(source.Quantity, pendingQuantity),
            AverageUnitCost = source.AverageUnitCost
        };
    }
}
