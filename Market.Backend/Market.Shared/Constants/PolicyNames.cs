namespace Market.Shared.Constants;

/// <summary>
/// Names of the authorization policies registered in Market.API (see <c>AddAuthorization</c>).
/// Use them with <c>[Authorize(Policy = PolicyNames.Admin)]</c> instead of repeating string literals.
/// </summary>
public static class PolicyNames
{
    /// <summary>
    /// Only users whose access token contains the claim <c>is_admin = "true"</c>.
    /// </summary>
    public const string Admin = "Admin";

    /// <summary>
    /// Polica (#9): the chain administrator OR a pharmacy manager (claim <c>is_admin</c> or <c>is_manager</c> =
    /// "true"). For data a manager has to READ but only the administrator may change, e.g. the suppliers a manager
    /// orders from (#12). A pharmacist gets 403.
    /// </summary>
    public const string AdminOrManager = "AdminOrManager";

    /// <summary>
    /// Polica (#12): only a pharmacy manager (claim <c>is_manager</c> = "true"). For actions that belong to one
    /// pharmacy and that the chain administrator only watches, e.g. creating, editing, sending and cancelling purchase
    /// orders. The administrator and a pharmacist get 403. The handlers then also check that the record belongs to the
    /// manager's own pharmacy.
    /// </summary>
    public const string Manager = "Manager";

    /// <summary>
    /// Polica (#13): a pharmacy employee, manager OR pharmacist (claim <c>is_manager</c> or <c>is_employee</c> = "true").
    /// For work done inside a pharmacy, e.g. receiving goods. The administrator (no pharmacy) gets 403; the handlers
    /// then check that the record belongs to the user's own pharmacy.
    /// </summary>
    public const string PharmacyStaff = "PharmacyStaff";
}
