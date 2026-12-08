namespace Market.Application.Modules.PurchaseOrders.Queries.GetById;

/// <summary>
/// Polica (#12): returns one purchase order with its lines (and, since #13, its goods receipts) as a DTO; 404 when it
/// does not exist, 403 when a manager or pharmacist asks for another pharmacy's order (acceptance criterion: "manager of pharmacy A cannot see orders of pharmacy B").
/// </summary>
public sealed class GetPurchaseOrderByIdQueryHandler(IAppDbContext ctx, IAppCurrentUser currentUser)
    : IRequestHandler<GetPurchaseOrderByIdQuery, GetPurchaseOrderByIdQueryDto>
{
    public async Task<GetPurchaseOrderByIdQueryDto> Handle(GetPurchaseOrderByIdQuery request, CancellationToken ct)
    {
        // One projection: header JOINs (pharmacy, supplier, creator) plus the lines with their medication. EF Core
        // loads the lines in the same round trip; nothing is tracked, the entity never leaves this handler.
        var order = await ctx.PurchaseOrders
            .AsNoTracking()
            .Where(x => x.Id == request.Id)
            .Select(x => new GetPurchaseOrderByIdQueryDto
            {
                Id = x.Id,
                Number = x.Number,
                Status = x.Status,
                PharmacyId = x.PharmacyId,
                PharmacyName = x.Pharmacy.Code + " " + x.Pharmacy.Name,
                SupplierId = x.SupplierId,
                SupplierName = x.Supplier.Name,
                CreatedByName = x.CreatedBy.Firstname + " " + x.CreatedBy.Lastname,
                CreatedAtUtc = x.CreatedAtUtc,
                OrderedAt = x.OrderedAt,
                ExpectedAt = x.ExpectedAt,
                Note = x.Note,
                Items = x.Items
                    .OrderBy(i => i.Id)
                    .Select(i => new GetPurchaseOrderByIdQueryItemDto
                    {
                        Id = i.Id,
                        MedicationId = i.MedicationId,
                        MedicationName = i.Medication.Name,
                        MedicationStrength = i.Medication.Strength,
                        AtcCode = i.Medication.AtcCode,
                        OrderedQuantity = i.OrderedQuantity,
                        ReceivedQuantity = i.ReceivedQuantity
                    })
                    .ToList()
            })
            .FirstOrDefaultAsync(ct)
            ?? throw new MarketNotFoundException($"Narudžba (ID={request.Id}) nije pronađena.");

        // Pharmacy scoping (#8): a manager or pharmacist (#13) sees only orders of their own pharmacy. The order has to be read first to
        // know its pharmacy; its data is simply not returned. 403 (not 404), the same choice as GetPharmacyById.
        if (!currentUser.IsAdmin && await currentUser.GetPharmacyIdAsync(ct) != order.PharmacyId)
            throw new MarketForbiddenException("Nemate pristup ovoj narudžbi.");

        // Polica (#13): the goods receipts of this order, newest first, in a second query (only after the access
        // check above, so another pharmacy's receipts are never read). The lot and medication are JOINs.
        order.Receipts = await ctx.GoodsReceiptItems
            .AsNoTracking()
            .Where(x => x.PurchaseOrderItem.PurchaseOrderId == order.Id)
            .OrderByDescending(x => x.ReceivedAt)
            .ThenBy(x => x.Id)
            .Select(x => new GetPurchaseOrderByIdQueryReceiptDto
            {
                Id = x.Id,
                ReceivedAt = x.ReceivedAt,
                DeliveryNoteNumber = x.DeliveryNoteNumber,
                MedicationName = x.Batch.Medication.Name,
                MedicationStrength = x.Batch.Medication.Strength,
                LotNumber = x.Batch.LotNumber,
                ExpiryDate = x.Batch.ExpiryDate,
                Quantity = x.Quantity,
                UnitCost = x.UnitCost,
                ReceivedByName = x.ReceivedBy.Firstname + " " + x.ReceivedBy.Lastname
            })
            .ToListAsync(ct);

        return order;
    }
}
