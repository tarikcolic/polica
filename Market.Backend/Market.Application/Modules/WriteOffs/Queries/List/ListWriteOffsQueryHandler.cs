using Market.Application.Modules.Stock.Common;

namespace Market.Application.Modules.WriteOffs.Queries.List;

/// <summary>
/// Polica (#20): one page of write-offs for the write-offs screen, newest proposal first, filtered by status and
/// (administrator only) pharmacy.
/// </summary>
/// <remarks>
/// Scoping like every stock list (#14): a manager or pharmacist ALWAYS sees only their own pharmacy, whatever the URL
/// says; the administrator sees the whole chain or the chosen pharmacy (read-only). Projected straight into the DTO: the
/// joins (stock item → pharmacy, batch → medication, reason, users) are one SQL statement.
/// </remarks>
public sealed class ListWriteOffsQueryHandler(
    IAppDbContext ctx,
    IAppCurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<ListWriteOffsQuery, PageResult<ListWriteOffsQueryDto>>
{
    public async Task<PageResult<ListWriteOffsQueryDto>> Handle(ListWriteOffsQuery request, CancellationToken ct)
    {
        var pharmacyId = await currentUser.GetVisiblePharmacyIdAsync(request.PharmacyId, ct);

        var query = ctx.WriteOffs.AsNoTracking();

        // The pharmacy of a write-off is the pharmacy of its stock item (there is no PharmacyId column).
        if (pharmacyId is { } id)
            query = query.Where(x => x.StockItem.PharmacyId == id);

        if (request.Status is not null)
            query = query.Where(x => x.Status == request.Status);

        var projected = query
            .OrderByDescending(x => x.RequestedAt)
            .ThenByDescending(x => x.Id)
            .Select(x => new ListWriteOffsQueryDto
            {
                Id = x.Id,
                Status = x.Status,
                StockItemId = x.StockItemId,
                PharmacyId = x.StockItem.PharmacyId,
                PharmacyName = x.StockItem.Pharmacy.Code + " " + x.StockItem.Pharmacy.Name,
                MedicationName = x.StockItem.Batch.Medication.Name,
                MedicationStrength = x.StockItem.Batch.Medication.Strength,
                LotNumber = x.StockItem.Batch.LotNumber,
                ExpiryDate = x.StockItem.Batch.ExpiryDate,
                Quantity = x.Quantity,
                StockQuantity = x.StockItem.Quantity,
                // IgnoreQueryFilters is not needed: a reason in use cannot be deleted (#20), so it is never filtered out.
                ReasonName = x.WriteOffReason.Name,
                Note = x.Note,
                RequestedAt = x.RequestedAt,
                RequestedByName = x.RequestedBy.Firstname + " " + x.RequestedBy.Lastname,
                ApprovedAt = x.ApprovedAt,
                ApprovedByName = x.ApprovedBy == null ? null : x.ApprovedBy.Firstname + " " + x.ApprovedBy.Lastname,
                RejectionNote = x.RejectionNote,
                CurrentUnitCost = x.StockItem.AverageUnitCost,
                UnitCostSnapshot = x.UnitCostSnapshot,
                // int × decimal? in SQL: NULL for a pending or rejected write-off.
                Loss = x.Quantity * x.UnitCostSnapshot
            });

        var page = await PageResult<ListWriteOffsQueryDto>.FromQueryableAsync(projected, request.Paging, ct);

        var today = timeProvider.GetToday();
        foreach (var row in page.Items)
            row.DaysLeft = ExpiryAlertRules.DaysLeft(row.ExpiryDate, today);

        return page;
    }
}
