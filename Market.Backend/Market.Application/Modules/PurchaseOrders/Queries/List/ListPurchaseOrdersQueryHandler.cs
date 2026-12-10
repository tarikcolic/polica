namespace Market.Application.Modules.PurchaseOrders.Queries.List;

/// <summary>
/// Polica (#12): returns one page of purchase orders, newest first, filtered by status, supplier, creation date and
/// (administrator only) pharmacy.
/// </summary>
public sealed class ListPurchaseOrdersQueryHandler(IAppDbContext ctx, IAppCurrentUser currentUser, TimeProvider timeProvider)
    : IRequestHandler<ListPurchaseOrdersQuery, PageResult<ListPurchaseOrdersQueryDto>>
{
    public async Task<PageResult<ListPurchaseOrdersQueryDto>> Handle(ListPurchaseOrdersQuery request, CancellationToken ct)
    {
        // Only BUILT here (IQueryable); FromQueryableAsync below runs it. AsNoTracking: read-only.
        // The global query filter (IsDeleted = 0) is applied automatically.
        var query = ctx.PurchaseOrders.AsNoTracking();

        // Pharmacy scoping (#8), in the handler and not only in the Angular guard:
        //   administrator → the whole chain, optionally one pharmacy (filter);
        //   manager or pharmacist → ALWAYS only their own pharmacy, whatever PharmacyId the URL carries
        //                           (#13: the pharmacist reads the orders to receive goods against them).
        if (currentUser.IsAdmin)
        {
            if (request.PharmacyId is not null)
                query = query.Where(x => x.PharmacyId == request.PharmacyId);
        }
        else
        {
            // Every non-admin user is a manager or a pharmacist with a pharmacy (#8); null would be broken data.
            var pharmacyId = await currentUser.GetPharmacyIdAsync(ct)
                ?? throw new MarketForbiddenException("Niste dodijeljeni nijednoj apoteci.");
            query = query.Where(x => x.PharmacyId == pharmacyId);
        }

        if (request.Status is not null)
            query = query.Where(x => x.Status == request.Status);

        // Polica (#21): "open" = waiting for (part of) the goods; the same condition as the dashboard card (DashboardCards).
        if (request.Open == true)
            query = query.Where(x => x.Status == PurchaseOrderStatus.Sent || x.Status == PurchaseOrderStatus.PartiallyReceived);

        if (request.SupplierId is not null)
            query = query.Where(x => x.SupplierId == request.SupplierId);

        // The filter days are Sarajevo days; CreatedAtUtc is UTC. ToUtcStartOfDay converts a day's start to UTC, and an
        // inclusive "to" day becomes "before the start of the next day" (see DateTimeExtensions).
        if (request.CreatedFrom is { } from)
        {
            var fromUtc = timeProvider.ToUtcStartOfDay(from);
            query = query.Where(x => x.CreatedAtUtc >= fromUtc);
        }

        if (request.CreatedTo is { } to)
        {
            var beforeUtc = timeProvider.ToUtcStartOfDay(to.AddDays(1));
            query = query.Where(x => x.CreatedAtUtc < beforeUtc);
        }

        // Newest first; ThenBy(Id) keeps the order stable between pages when two rows have the same timestamp.
        // Projection into the DTO: x.Pharmacy / x.Supplier are JOINs and x.Items.Count() is a COUNT subquery, all in the
        // same SQL statement (no Include, no query per row, no N+1).
        var projected = query
            .OrderByDescending(x => x.CreatedAtUtc)
            .ThenByDescending(x => x.Id)
            .Select(x => new ListPurchaseOrdersQueryDto
            {
                Id = x.Id,
                Number = x.Number,
                Status = x.Status,
                PharmacyName = x.Pharmacy.Code + " " + x.Pharmacy.Name,
                SupplierName = x.Supplier.Name,
                CreatedAtUtc = x.CreatedAtUtc,
                OrderedAt = x.OrderedAt,
                ExpectedAt = x.ExpectedAt,
                ItemCount = x.Items.Count()
            });

        // Two SQL queries: COUNT(*) for the total, then OFFSET/FETCH for the requested page.
        return await PageResult<ListPurchaseOrdersQueryDto>.FromQueryableAsync(projected, request.Paging, ct);
    }
}
