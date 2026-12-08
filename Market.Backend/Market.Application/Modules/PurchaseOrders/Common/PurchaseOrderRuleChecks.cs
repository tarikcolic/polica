using FluentValidation.Results;

namespace Market.Application.Modules.PurchaseOrders.Common;

/// <summary>
/// Polica (#12): the purchase order rules that need the database or the current user, shared by the command handlers
/// (create, update, send, cancel), so each rule is written once.
/// </summary>
/// <remarks>
/// Extension methods, like EmployeeRuleChecks (#8): a handler calls <c>await ctx.FindDraftProblemsAsync(request, ct)</c>.
/// The transition rules themselves (what may happen in which status) are NOT here; they are methods of
/// PurchaseOrderEntity (Domain), because they need only the order itself.
/// </remarks>
public static class PurchaseOrderRuleChecks
{
    /// <summary>
    /// Issue #12: "only the manager of the PO's pharmacy creates, edits, sends, cancels". Returns the manager's own
    /// PharmacyId, read from the DATABASE for this request (IAppCurrentUser.GetPharmacyIdAsync, #8), never from the
    /// request body or the JWT.
    /// </summary>
    /// <exception cref="MarketForbiddenException">Not a manager (the administrator only reads), or no pharmacy.</exception>
    public static async Task<int> GetManagerPharmacyIdAsync(this IAppCurrentUser currentUser, CancellationToken ct)
    {
        // Defense in depth: the endpoints have the "Manager" policy; the handler checks the role again.
        if (!currentUser.IsManager)
            throw new MarketForbiddenException("Narudžbe kreira i mijenja samo voditelj apoteke.");

        // A manager always has a pharmacy (employee validators, #8); null would be broken data, so: no access.
        return await currentUser.GetPharmacyIdAsync(ct)
            ?? throw new MarketForbiddenException("Niste dodijeljeni nijednoj apoteci.");
    }

    /// <summary>
    /// Polica (#13): the PharmacyId of a pharmacy EMPLOYEE (manager or pharmacist), read from the database for this
    /// request. Used where issue #13 says "user belongs to the PO's pharmacy" (goods receipt): both roles work in the
    /// pharmacy, the administrator does not (no pharmacy).
    /// </summary>
    /// <exception cref="MarketForbiddenException">The administrator, or a user without a pharmacy.</exception>
    public static async Task<int> GetPharmacyStaffPharmacyIdAsync(this IAppCurrentUser currentUser, CancellationToken ct)
    {
        // Defense in depth: the endpoint has the "PharmacyStaff" policy.
        if (!currentUser.IsManager && !currentUser.IsEmployee)
            throw new MarketForbiddenException("Robu zaprimaju zaposleni apoteke (voditelj ili farmaceut).");

        return await currentUser.GetPharmacyIdAsync(ct)
            ?? throw new MarketForbiddenException("Niste dodijeljeni nijednoj apoteci.");
    }

    /// <summary>
    /// Loads an order WITH its lines and TRACKED (the handler changes it and saves), after checking that it belongs to
    /// <paramref name="pharmacyId"/>.
    /// </summary>
    /// <exception cref="MarketNotFoundException">No such order (404).</exception>
    /// <exception cref="MarketForbiddenException">The order belongs to another pharmacy (403, as GetPharmacyById in #8).</exception>
    public static async Task<PurchaseOrderEntity> LoadOwnOrderForChangeAsync(
        this IAppDbContext ctx, int orderId, int pharmacyId, CancellationToken ct)
    {
        // Include(x => x.Items): the entity's methods need the lines (SyncLines, "has anything been received?").
        // No AsNoTracking: EF must notice the changes the methods make, so SaveChangesAsync can write them.
        var order = await ctx.PurchaseOrders
            .Include(x => x.Items)
            .FirstOrDefaultAsync(x => x.Id == orderId, ct)
            ?? throw new MarketNotFoundException($"Narudžba (ID={orderId}) nije pronađena.");

        if (order.PharmacyId != pharmacyId)
            throw new MarketForbiddenException("Nemate pristup ovoj narudžbi.");

        return order;
    }

    /// <summary>
    /// The database rules of a draft (issue #12: "supplier and medications must be active"), checked on create and
    /// update. Returns field errors (empty list = all good), so the handler can throw them together as one
    /// ValidationException (400) and the form shows each one under its field:
    /// "supplierId" for the supplier, "items[i].medicationId" for a line.
    /// </summary>
    public static async Task<List<ValidationFailure>> FindDraftProblemsAsync(
        this IAppDbContext ctx, IPurchaseOrderFields fields, CancellationToken ct)
    {
        var failures = new List<ValidationFailure>();

        // Only the two columns that are needed; null = no such supplier (or soft-deleted: global query filter).
        var supplier = await ctx.Suppliers
            .AsNoTracking()
            .Where(x => x.Id == fields.SupplierId)
            .Select(x => new { x.Name, x.IsActive })
            .FirstOrDefaultAsync(ct);

        if (supplier is null)
            failures.Add(new ValidationFailure(nameof(IPurchaseOrderFields.SupplierId), "Odabrani dobavljač ne postoji."));
        else if (!supplier.IsActive)
            failures.Add(new ValidationFailure(nameof(IPurchaseOrderFields.SupplierId),
                $"Dobavljač {supplier.Name} je deaktiviran i ne može mu se slati narudžba."));

        // All medications of the request in ONE query (WHERE Id IN (...)), then a dictionary by Id for the loop below,
        // instead of one query per line.
        var medicationIds = fields.Items.Select(x => x.MedicationId).Distinct().ToList();
        var medications = await ctx.Medications
            .AsNoTracking()
            .Where(x => medicationIds.Contains(x.Id))
            .Select(x => new { x.Id, x.Name, x.Strength, x.IsActive })
            .ToDictionaryAsync(x => x.Id, ct);

        for (var i = 0; i < fields.Items.Count; i++)
        {
            var path = $"{nameof(IPurchaseOrderFields.Items)}[{i}].{nameof(PurchaseOrderItemInput.MedicationId)}";

            if (!medications.TryGetValue(fields.Items[i].MedicationId, out var medication))
                failures.Add(new ValidationFailure(path, "Odabrani lijek ne postoji."));
            else if (!medication.IsActive)
                failures.Add(new ValidationFailure(path,
                    $"Lijek {medication.Name} {medication.Strength} je deaktiviran; uklonite ga iz narudžbe."));
        }

        return failures;
    }

    /// <summary>
    /// The same "active supplier and medications" rule at the moment of SENDING (between saving the draft and sending
    /// it, the administrator may have deactivated something). Here it is a 409 with one message, not field errors:
    /// the send button has no fields, and the manager has to edit the draft to fix it.
    /// </summary>
    /// <param name="order">The order with its lines loaded.</param>
    /// <exception cref="MarketBusinessRuleException">Something on the order is no longer active.</exception>
    public static async Task EnsureSupplierAndMedicationsActiveAsync(
        this IAppDbContext ctx, PurchaseOrderEntity order, CancellationToken ct)
    {
        var problems = new List<string>();

        var supplier = await ctx.Suppliers
            .AsNoTracking()
            .Where(x => x.Id == order.SupplierId)
            .Select(x => new { x.Name, x.IsActive })
            .FirstOrDefaultAsync(ct);

        if (supplier is null)
            problems.Add("dobavljač više ne postoji");
        else if (!supplier.IsActive)
            problems.Add($"dobavljač {supplier.Name} je deaktiviran");

        var medicationIds = order.Items.Select(x => x.MedicationId).ToList();
        var inactive = await ctx.Medications
            .AsNoTracking()
            .Where(x => medicationIds.Contains(x.Id) && !x.IsActive)
            .Select(x => x.Name + " " + x.Strength)
            .ToListAsync(ct);

        if (inactive.Count != 0)
            problems.Add($"deaktivirani lijekovi: {string.Join(", ", inactive)}");

        if (problems.Count != 0)
        {
            throw new MarketBusinessRuleException("purchaseOrder.send.inactive",
                $"Narudžba {order.Number} se ne može poslati ({string.Join("; ", problems)}). Izmijenite nacrt prije slanja.");
        }
    }

    /// <summary>Request lines → Domain values for PurchaseOrderEntity.CreateDraft / UpdateDraft.</summary>
    public static List<PurchaseOrderLine> ToLines(this IPurchaseOrderFields fields) =>
        fields.Items.Select(x => new PurchaseOrderLine(x.MedicationId, x.OrderedQuantity)).ToList();
}
