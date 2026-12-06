namespace Market.Application.Abstractions;

/// <summary>
/// Represents the currently logged-in user in the system.
/// </summary>
public interface IAppCurrentUser
{
    /// <summary>
    /// User identifier (UserId).
    /// </summary>
    int? UserId { get; }

    /// <summary>
    /// User Email. (optional)
    /// </summary>
    string? Email { get; }

    /// <summary>
    /// Indicates whether the user is logged in.
    /// </summary>
    bool IsAuthenticated { get; }

    /// <summary>
    /// Indicates whether the user is an administrator.
    /// </summary>
    bool IsAdmin { get; }

    /// <summary>
    /// Indicates whether the user is a manager.
    /// </summary>
    bool IsManager { get; }

    /// <summary>
    /// Indicates whether the user is a regular employee.
    /// </summary>
    bool IsEmployee { get; }

    /// <summary>
    /// Polica (#8): Id of the pharmacy the logged-in user works in, or null for the administrator (and for a request
    /// without a logged-in user, e.g. a background job).
    /// </summary>
    /// <remarks>
    /// Unlike the properties above, this value does NOT come from the JWT: it is read from the Users table, once per
    /// request. With a claim, an employee moved to another pharmacy would keep the old pharmacy's data until their
    /// access token is refreshed (up to 15 minutes); read from the database, the move counts on the next request.
    /// It is a method with a CancellationToken (not a property) because it runs a database query.
    /// Every handler used by a manager or a pharmacist filters by this value (issues #12-#21); the check lives in the
    /// handler, not only in the Angular guard.
    /// </remarks>
    Task<int?> GetPharmacyIdAsync(CancellationToken ct);
}