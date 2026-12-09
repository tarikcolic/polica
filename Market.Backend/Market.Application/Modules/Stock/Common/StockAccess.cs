namespace Market.Application.Modules.Stock.Common;

/// <summary>
/// Polica (#14): who sees and who changes which pharmacy's stock. Shared by the two stock queries and the shelf location
/// command, so the rule "a manager or pharmacist only ever sees their own pharmacy" is written once.
/// </summary>
/// <remarks>
/// Extension methods on <see cref="IAppCurrentUser"/>, like PurchaseOrderRuleChecks (#12): a handler calls
/// <c>await currentUser.GetVisiblePharmacyIdAsync(request.PharmacyId, ct)</c>.
/// The PharmacyId of an employee is read from the DATABASE for every request (IAppCurrentUser.GetPharmacyIdAsync, #8),
/// never from the URL or the JWT, so it cannot be faked and a moved employee sees the new pharmacy at once.
/// </remarks>
public static class StockAccess
{
    /// <summary>
    /// The pharmacy whose stock the current user may see in this request, or null = the whole chain.
    /// <list type="bullet">
    /// <item>Administrator: the pharmacy chosen in the filter (<paramref name="requestedPharmacyId"/>), or null when no
    /// pharmacy is chosen (issue #14: "admin can filter by pharmacy").</item>
    /// <item>Manager or pharmacist: ALWAYS their own pharmacy; a pharmacyId in the URL is ignored, so changing the URL by
    /// hand never shows another pharmacy's stock.</item>
    /// </list>
    /// </summary>
    /// <exception cref="MarketForbiddenException">A manager or pharmacist without a pharmacy (broken data, #8).</exception>
    public static async Task<int?> GetVisiblePharmacyIdAsync(
        this IAppCurrentUser currentUser, int? requestedPharmacyId, CancellationToken ct)
    {
        if (currentUser.IsAdmin)
            return requestedPharmacyId;

        return await currentUser.GetPharmacyIdAsync(ct)
            ?? throw new MarketForbiddenException("Niste dodijeljeni nijednoj apoteci.");
    }

    /// <summary>
    /// The PharmacyId of a pharmacy EMPLOYEE (manager or pharmacist), for actions that CHANGE stock data (here the shelf
    /// location). The administrator only reads stock, like purchase orders (#12) and receipts (#13): the administrator
    /// belongs to no pharmacy and does not work on its shelves.
    /// </summary>
    /// <exception cref="MarketForbiddenException">The administrator, or a user without a pharmacy.</exception>
    public static async Task<int> GetStockStaffPharmacyIdAsync(this IAppCurrentUser currentUser, CancellationToken ct)
    {
        // Defense in depth: the endpoint already has the "PharmacyStaff" policy (manager or pharmacist).
        if (!currentUser.IsManager && !currentUser.IsEmployee)
            throw new MarketForbiddenException("Zalihe mijenjaju zaposleni apoteke (voditelj ili farmaceut).");

        return await currentUser.GetPharmacyIdAsync(ct)
            ?? throw new MarketForbiddenException("Niste dodijeljeni nijednoj apoteci.");
    }
}
