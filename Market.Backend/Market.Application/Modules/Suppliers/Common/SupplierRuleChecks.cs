namespace Market.Application.Modules.Suppliers.Common;

/// <summary>
/// Polica (#9): the supplier rules that need the database, shared by the create and update handlers and by the
/// JIB availability check that the Angular async validator calls.
/// </summary>
/// <remarks>
/// One method for "is this JIB taken" means the form's live check (GET tax-number-available) and the final check on
/// save (POST/PUT) can never disagree: they run exactly the same query.
/// </remarks>
public static class SupplierRuleChecks
{
    /// <summary>
    /// true when another supplier (not <paramref name="exceptSupplierId"/>, the one being edited) already has this JIB.
    /// </summary>
    /// <remarks>
    /// A plain == is enough: a JIB is digits only (validator), so there is no letter case or spacing to normalize.
    /// The global query filter hides soft-deleted suppliers, the same rows the filtered unique index
    /// IX_Suppliers_TaxNumber ignores. "x.Id != null" is true for every row, so on create (exceptSupplierId = null)
    /// no supplier is excluded.
    /// </remarks>
    public static Task<bool> IsTaxNumberTakenAsync(
        this IAppDbContext ctx, string taxNumber, int? exceptSupplierId, CancellationToken ct)
    {
        return ctx.Suppliers.AnyAsync(x => x.Id != exceptSupplierId && x.TaxNumber == taxNumber, ct);
    }
}
