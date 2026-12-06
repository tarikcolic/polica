namespace Market.Application.Modules.Employees.Common;

/// <summary>
/// Polica (#8): the employee rules that need the database, shared by the create, update and activate handlers,
/// so each rule is written once.
/// </summary>
/// <remarks>
/// Extension methods on IAppDbContext (like UserSessionExtensions in Auth): a handler calls
/// <c>await ctx.IsEmailTakenAsync(...)</c>. None of them saves anything; they only read, and the handler decides
/// what the answer means for its request (a field error on create/update, a 409 on activation).
/// The global query filter hides soft-deleted users and pharmacies in all of them, the same rows the filtered
/// unique indexes ignore.
/// </remarks>
public static class EmployeeRuleChecks
{
    /// <summary>
    /// The form in which emails are stored and compared: trimmed and lowercase. Login also compares in lowercase
    /// (LoginCommandHandler), so "Amra@Polica.local" and "amra@polica.local" are the same account.
    /// </summary>
    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    /// <summary>
    /// true when another user (not <paramref name="exceptUserId"/>, the one being edited) already has this email.
    /// The starter's rule; the filtered unique index IX_Users_Email is the last guard behind it.
    /// </summary>
    public static Task<bool> IsEmailTakenAsync(
        this IAppDbContext ctx, string normalizedEmail, int? exceptUserId, CancellationToken ct)
    {
        // ToLower() on the column as well, as in LoginCommandHandler: accounts created before this rule may have
        // capital letters in the stored email.
        return ctx.Users.AnyAsync(x => x.Id != exceptUserId && x.Email.ToLower() == normalizedEmail, ct);
    }

    /// <summary>
    /// Business rule of #8, part 2: the pharmacy a manager or pharmacist is ASSIGNED to must exist and be active.
    /// Returns the error message, or null when the pharmacy is fine.
    /// </summary>
    /// <remarks>
    /// The update handler calls this only when the pharmacy changes. An employee whose pharmacy was deactivated later
    /// can still be edited (e.g. a typo in the name) without being moved first.
    /// </remarks>
    public static async Task<string?> FindPharmacyProblemAsync(
        this IAppDbContext ctx, int pharmacyId, CancellationToken ct)
    {
        // Only the one column that is needed; null = no such pharmacy.
        var pharmacy = await ctx.Pharmacies
            .AsNoTracking()
            .Where(x => x.Id == pharmacyId)
            .Select(x => new { x.IsActive })
            .FirstOrDefaultAsync(ct);

        if (pharmacy is null)
            return "Odabrana apoteka ne postoji.";

        if (!pharmacy.IsActive)
            return "Odabrana apoteka je deaktivirana.";

        return null;
    }

    /// <summary>
    /// Business rule of #8: at most one ACTIVE manager per pharmacy. Returns "Firstname Lastname" of the pharmacy's
    /// other active manager (not <paramref name="exceptUserId"/>), or null when there is none.
    /// </summary>
    /// <remarks>
    /// Same condition as the filter of the unique index IX_Users_PharmacyId_OneActiveManager
    /// (IsManager, IsEnabled, not deleted), so the handler rejects exactly what the database would reject, but with
    /// a readable message that names the current manager.
    /// </remarks>
    public static Task<string?> FindOtherActiveManagerAsync(
        this IAppDbContext ctx, int pharmacyId, int? exceptUserId, CancellationToken ct)
    {
        return ctx.Users
            .AsNoTracking()
            .Where(x => x.Id != exceptUserId && x.PharmacyId == pharmacyId && x.IsManager && x.IsEnabled)
            .Select(x => x.Firstname + " " + x.Lastname)
            .FirstOrDefaultAsync(ct);
    }
}
