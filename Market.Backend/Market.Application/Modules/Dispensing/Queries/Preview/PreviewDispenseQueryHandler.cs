using Market.Application.Modules.Dispensing.Common;
using Market.Application.Modules.Stock.Common;

namespace Market.Application.Modules.Dispensing.Queries.Preview;

/// <summary>
/// Polica (#15): runs the FEFO allocation for the requested lines on the pharmacy's current stock and returns which lots
/// would be used, without saving anything (issue #15: "allocation preview endpoint, same allocator, no save").
/// </summary>
/// <remarks>
/// The allocation itself is <see cref="DispenseAllocation.PlanAsync"/>, the same method the create handler calls, with
/// forUpdate: false (AsNoTracking, nothing is changed or saved).
/// A line that is not covered is NOT an error here: the dialog shows "traženo 10, dostupno 7" next to it, so the
/// pharmacist can lower the quantity. Only an unknown or deactivated medication is a 400 (there is nothing to preview).
/// </remarks>
public sealed class PreviewDispenseQueryHandler(
    IAppDbContext ctx,
    IAppCurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<PreviewDispenseQuery, PreviewDispenseQueryDto>
{
    public async Task<PreviewDispenseQueryDto> Handle(PreviewDispenseQuery request, CancellationToken ct)
    {
        // Same access rule as dispensing itself: a manager or pharmacist, on the own pharmacy's stock (403 otherwise).
        var pharmacyId = await currentUser.GetStockStaffPharmacyIdAsync(ct);

        var plan = await ctx.PlanAsync(pharmacyId, request.Lines, timeProvider.GetToday(), forUpdate: false, ct);

        if (plan.Failures.Count != 0)
            throw new ValidationException(plan.Failures);

        // Domain result → DTO. An allocation knows only the stock item's Id; lot, expiry and shelf come from the loaded
        // stock items (plan.StockItems, with their Batch). The allocations are already in FEFO order.
        var lines = plan.Lines
            .Select(line => new PreviewDispenseLineDto
            {
                MedicationId = line.Medication.Id,
                MedicationName = line.Medication.Name,
                MedicationStrength = line.Medication.Strength,
                AtcCode = line.Medication.AtcCode,
                IsPrescriptionOnly = line.Medication.IsPrescriptionOnly,
                RequestedQuantity = line.Allocation.RequestedQuantity,
                AvailableQuantity = line.Allocation.Available,
                IsCovered = line.Allocation.IsSuccess,
                Allocations = line.Allocation.Allocations
                    .Select(allocation =>
                    {
                        var stockItem = plan.StockItems[allocation.StockItemId];
                        return new PreviewDispenseAllocationDto
                        {
                            StockItemId = stockItem.Id,
                            LotNumber = stockItem.Batch.LotNumber,
                            ExpiryDate = stockItem.Batch.ExpiryDate,
                            ShelfLocation = stockItem.ShelfLocation,
                            Quantity = allocation.Quantity
                        };
                    })
                    .ToList()
            })
            .ToList();

        return new PreviewDispenseQueryDto
        {
            AllCovered = lines.All(x => x.IsCovered),
            Lines = lines
        };
    }
}
