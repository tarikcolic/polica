using Market.Application.Modules.Stock.Common;

namespace Market.Application.Modules.WriteOffs.Queries.Losses;

/// <summary>
/// Polica (#20): the loss report: approved write-offs, filtered by approval month range, pharmacy and reason, with the
/// total loss in KM. Acceptance criterion: "approved write-off reduces stock and appears in the loss report".
/// </summary>
/// <remarks>
/// Who: the administrator (whole chain, or one pharmacy with the filter) and a manager (always their own pharmacy). The
/// endpoint has the "AdminOrManager" policy; a pharmacist gets 403 (losses are a management figure).
/// Three SQL statements over the same filtered query: COUNT + the page (FromQueryableAsync) and one aggregate for both
/// totals (SUM of the packs and of Quantity × UnitCostSnapshot). The totals are computed by the database over ALL
/// rows, not added up from the page in memory.
/// </remarks>
public sealed class GetLossReportQueryHandler(
    IAppDbContext ctx,
    IAppCurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<GetLossReportQuery, GetLossReportQueryDto>
{
    public async Task<GetLossReportQueryDto> Handle(GetLossReportQuery request, CancellationToken ct)
    {
        // Defense in depth: the endpoint already has the "AdminOrManager" policy.
        if (!currentUser.IsAdmin && !currentUser.IsManager)
            throw new MarketForbiddenException("Izvještaj o gubicima vide administrator i voditelj apoteke.");

        // Administrator → the chosen pharmacy or null (chain); manager → always their own (#14).
        var pharmacyId = await currentUser.GetVisiblePharmacyIdAsync(request.PharmacyId, ct);

        // The month range: day 1 of each month; defaults = the last 12 months including the current one.
        var today = timeProvider.GetToday();
        var currentMonth = new DateOnly(today.Year, today.Month, 1);
        var fromMonth = request.FromMonth is { } f ? new DateOnly(f.Year, f.Month, 1) : currentMonth.AddMonths(-11);
        var toMonth = request.ToMonth is { } t ? new DateOnly(t.Year, t.Month, 1) : currentMonth;

        // ApprovedAt is UTC; the months are Sarajevo months. From the start of the first month (Sarajevo midnight in UTC)
        // to before the start of the month AFTER the last one (the same pattern as the dispense date filter, #15).
        var fromUtc = timeProvider.ToUtcStartOfDay(fromMonth);
        var beforeUtc = timeProvider.ToUtcStartOfDay(toMonth.AddMonths(1));

        var query = ctx.WriteOffs
            .AsNoTracking()
            .Where(x => x.Status == WriteOffStatus.Approved && x.ApprovedAt >= fromUtc && x.ApprovedAt < beforeUtc);

        if (pharmacyId is { } id)
            query = query.Where(x => x.StockItem.PharmacyId == id);

        if (request.WriteOffReasonId is { } reasonId)
            query = query.Where(x => x.WriteOffReasonId == reasonId);

        // Both totals in ONE SQL statement: GROUP BY a constant puts every row in one group, and the two SUMs run over
        // it. No rows → no group → null → zeros below.
        var totals = await query
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Quantity = g.Sum(x => x.Quantity),
                // An approved write-off always has its snapshot (CHECK CK_WriteOffs_UnitCostSnapshot); ?? 0 only
                // satisfies the compiler.
                Loss = g.Sum(x => x.Quantity * (x.UnitCostSnapshot ?? 0m))
            })
            .FirstOrDefaultAsync(ct);

        var projected = query
            .OrderByDescending(x => x.ApprovedAt)
            .ThenByDescending(x => x.Id)
            .Select(x => new LossReportRowDto
            {
                Id = x.Id,
                ApprovedAt = x.ApprovedAt!.Value,
                PharmacyName = x.StockItem.Pharmacy.Code + " " + x.StockItem.Pharmacy.Name,
                MedicationName = x.StockItem.Batch.Medication.Name,
                MedicationStrength = x.StockItem.Batch.Medication.Strength,
                LotNumber = x.StockItem.Batch.LotNumber,
                ExpiryDate = x.StockItem.Batch.ExpiryDate,
                ReasonName = x.WriteOffReason.Name,
                Note = x.Note,
                Quantity = x.Quantity,
                UnitCost = x.UnitCostSnapshot ?? 0m,
                Loss = x.Quantity * (x.UnitCostSnapshot ?? 0m),
                RequestedByName = x.RequestedBy.Firstname + " " + x.RequestedBy.Lastname,
                ApprovedByName = x.ApprovedBy!.Firstname + " " + x.ApprovedBy.Lastname
            });

        var rows = await PageResult<LossReportRowDto>.FromQueryableAsync(projected, request.Paging, ct);

        return new GetLossReportQueryDto
        {
            Rows = rows,
            TotalLoss = totals?.Loss ?? 0m,
            TotalQuantity = totals?.Quantity ?? 0,
            FromMonth = fromMonth,
            ToMonth = toMonth
        };
    }
}
