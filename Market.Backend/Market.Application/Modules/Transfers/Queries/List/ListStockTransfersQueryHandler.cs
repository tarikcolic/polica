using Market.Application.Modules.Stock.Common;

namespace Market.Application.Modules.Transfers.Queries.List;

/// <summary>
/// Polica (#18): one page of transfers for the transfers screen, newest request first, filtered by direction (the
/// Outgoing / Incoming tabs), status and (administrator only) pharmacy.
/// </summary>
/// <remarks>
/// Projected straight into the DTO with Select: transfer → source stock item → pharmacy and batch → medication, the
/// destination pharmacy and the two users become JOINs of one SQL statement (no Include, no query per row).
/// FromQueryableAsync adds the COUNT(*) for the paginator.
/// Read by every role (issue #19 needs the pharmacist to see the transfers to ship and receive them); the actions are
/// separate endpoints with their own checks.
/// </remarks>
public sealed class ListStockTransfersQueryHandler(
    IAppDbContext ctx,
    IAppCurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<ListStockTransfersQuery, PageResult<ListStockTransfersQueryDto>>
{
    public async Task<PageResult<ListStockTransfersQueryDto>> Handle(ListStockTransfersQuery request, CancellationToken ct)
    {
        // Scoping (#8, #14): administrator → the chosen pharmacy or the whole chain (null); manager or pharmacist → ALWAYS
        // their own pharmacy, whatever pharmacyId the URL carries. (The same helper as the stock and alert lists.)
        var pharmacyId = await currentUser.GetVisiblePharmacyIdAsync(request.PharmacyId, ct);

        // Only BUILT here (IQueryable); FromQueryableAsync below runs it. AsNoTracking: read-only.
        var query = ctx.StockTransfers.AsNoTracking();

        // The pharmacy's side of the transfer. The source pharmacy is the pharmacy of the source stock item (there is no
        // FromPharmacyId column), so "outgoing" is a JOIN to StockItems; "incoming" uses the ToPharmacyId column.
        // Without a pharmacy (administrator, no filter) the direction means nothing, and every transfer is shown.
        if (pharmacyId is { } id)
        {
            query = request.Direction switch
            {
                TransferDirection.Outgoing => query.Where(x => x.FromStockItem.PharmacyId == id),
                TransferDirection.Incoming => query.Where(x => x.ToPharmacyId == id),
                _ => query.Where(x => x.FromStockItem.PharmacyId == id || x.ToPharmacyId == id)
            };
        }

        if (request.Status is not null)
            query = query.Where(x => x.Status == request.Status);

        // Polica (#21): the same condition as the dashboard card "Transferi u toku" (DashboardCards).
        if (request.InProgress == true)
            query = query.Where(x => x.Status == StockTransferStatus.Requested
                                     || x.Status == StockTransferStatus.Approved
                                     || x.Status == StockTransferStatus.Shipped);

        // Newest request first; ThenBy(Id) keeps the order stable between pages when two rows have the same time.
        var projected = query
            .OrderByDescending(x => x.RequestedAt)
            .ThenByDescending(x => x.Id)
            .Select(x => new ListStockTransfersQueryDto
            {
                Id = x.Id,
                Status = x.Status,
                StockItemId = x.FromStockItemId,
                FromPharmacyId = x.FromStockItem.PharmacyId,
                FromPharmacyName = x.FromStockItem.Pharmacy.Code + " " + x.FromStockItem.Pharmacy.Name,
                ToPharmacyId = x.ToPharmacyId,
                ToPharmacyName = x.ToPharmacy.Code + " " + x.ToPharmacy.Name,
                MedicationName = x.FromStockItem.Batch.Medication.Name,
                MedicationStrength = x.FromStockItem.Batch.Medication.Strength,
                LotNumber = x.FromStockItem.Batch.LotNumber,
                ExpiryDate = x.FromStockItem.Batch.ExpiryDate,
                Quantity = x.Quantity,
                Reason = x.Reason,
                RequestedAt = x.RequestedAt,
                RequestedByName = x.RequestedBy.Firstname + " " + x.RequestedBy.Lastname,
                ApprovedAt = x.ApprovedAt,
                // LEFT JOIN to Users: null while nobody has decided.
                ApprovedByName = x.ApprovedBy == null ? null : x.ApprovedBy.Firstname + " " + x.ApprovedBy.Lastname,
                RejectionNote = x.RejectionNote,
                // Polica (#19): two more LEFT JOINs to Users, null until the step has happened.
                ShippedAt = x.ShippedAt,
                ShippedByName = x.ShippedBy == null ? null : x.ShippedBy.Firstname + " " + x.ShippedBy.Lastname,
                ReceivedAt = x.ReceivedAt,
                ReceivedByName = x.ReceivedBy == null ? null : x.ReceivedBy.Firstname + " " + x.ReceivedBy.Lastname
            });

        var page = await PageResult<ListStockTransfersQueryDto>.FromQueryableAsync(projected, request.Paging, ct);

        // Days left for the rows of this page only, with the same pure function as the stock overview (#14).
        var today = timeProvider.GetToday();
        foreach (var row in page.Items)
            row.DaysLeft = ExpiryAlertRules.DaysLeft(row.ExpiryDate, today);

        return page;
    }
}
