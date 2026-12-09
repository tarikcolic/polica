using Market.Application.Modules.Transfers.Common;

namespace Market.Application.Modules.Transfers.Queries.Source;

/// <summary>
/// Polica (#18): reads the batch to move for step 1 of the transfer stepper, with its available quantity.
/// </summary>
/// <remarks>
/// Two small reads: the stock item with its batch, medication and pharmacy (one projection, JOINs), and the SUM of its
/// open transfers. The available quantity is computed with the same Domain function the request uses
/// (StockTransferEntity.AvailableQuantity), so the form's maximum and the server's rule can never differ.
/// </remarks>
public sealed class GetTransferSourceQueryHandler(
    IAppDbContext ctx,
    IAppCurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<GetTransferSourceQuery, GetTransferSourceQueryDto>
{
    public async Task<GetTransferSourceQueryDto> Handle(GetTransferSourceQuery request, CancellationToken ct)
    {
        // Only a manager (the "Manager" policy on the endpoint, checked again here), with their pharmacy from the database.
        var pharmacyId = await currentUser.GetTransferManagerPharmacyIdAsync(ct);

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
                x.Batch.Medication.AtcCode,
                x.Batch.LotNumber,
                x.Batch.ExpiryDate,
                x.Batch.IsRecalled,
                x.Quantity
            })
            .FirstOrDefaultAsync(ct)
            ?? throw new MarketNotFoundException($"Stavka zalihe (ID={request.StockItemId}) nije pronađena.");

        // A batch of another pharmacy cannot be requested by this manager (issue #18: the source pharmacy's manager).
        // Checked before any of its data is returned.
        if (source.PharmacyId != pharmacyId)
            throw new MarketForbiddenException("Serija nije na zalihi vaše apoteke.");

        var openTransferQuantity = await ctx.GetOpenTransferQuantityAsync(source.Id, ct);
        var available = StockTransferEntity.AvailableQuantity(source.Quantity, openTransferQuantity);
        var daysLeft = ExpiryAlertRules.DaysLeft(source.ExpiryDate, timeProvider.GetToday());

        return new GetTransferSourceQueryDto
        {
            StockItemId = source.Id,
            PharmacyId = source.PharmacyId,
            PharmacyName = source.PharmacyName,
            MedicationName = source.MedicationName,
            MedicationStrength = source.MedicationStrength,
            AtcCode = source.AtcCode,
            LotNumber = source.LotNumber,
            ExpiryDate = source.ExpiryDate,
            DaysLeft = daysLeft,
            IsRecalled = source.IsRecalled,
            Quantity = source.Quantity,
            OpenTransferQuantity = openTransferQuantity,
            AvailableQuantity = available,
            // The same "usable" rule as the request: expired = 0 days left or fewer (FefoAllocator.IsUsable, #15).
            CanBeMoved = daysLeft > 0 && !source.IsRecalled && available > 0
        };
    }
}
