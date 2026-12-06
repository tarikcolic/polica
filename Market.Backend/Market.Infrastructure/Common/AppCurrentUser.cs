using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Market.Application.Abstractions;

namespace Market.Infrastructure.Common;

/// <summary>
/// Implementation of IAppCurrentUser that reads data from a JWT token.
/// </summary>
/// <remarks>
/// Polica (#8): also reads the user's PharmacyId from the database (<see cref="GetPharmacyIdAsync"/>).
/// Registered as SCOPED (Infrastructure DependencyInjection): one instance per HTTP request, so the cached value
/// below belongs to exactly one request and is never shared between users.
/// </remarks>
public sealed class AppCurrentUser(IHttpContextAccessor httpContextAccessor, IAppDbContext db)
    : IAppCurrentUser
{
    private readonly ClaimsPrincipal? _user = httpContextAccessor.HttpContext?.User;

    /// <summary>
    /// Polica (#8): PharmacyId once it has been read in this request. A Task (not an int?) so that two calls in the
    /// same request share one query; null = not read yet.
    /// </summary>
    private Task<int?>? _pharmacyId;

    public int? UserId =>
        int.TryParse(_user?.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id
            : null;

    public string? Email =>
        _user?.FindFirstValue(ClaimTypes.Email);

    public bool IsAuthenticated =>
        _user?.Identity?.IsAuthenticated ?? false;

    public bool IsAdmin =>
        _user?.FindFirstValue("is_admin")?.Equals("true", StringComparison.OrdinalIgnoreCase) ?? false;

    public bool IsManager =>
        _user?.FindFirstValue("is_manager")?.Equals("true", StringComparison.OrdinalIgnoreCase) ?? false;

    public bool IsEmployee =>
        _user?.FindFirstValue("is_employee")?.Equals("true", StringComparison.OrdinalIgnoreCase) ?? false;

    /// <summary>
    /// Polica (#8): see <see cref="IAppCurrentUser.GetPharmacyIdAsync"/>. The first call runs the query, later calls
    /// in the same request get the same result without touching the database again.
    /// </summary>
    public Task<int?> GetPharmacyIdAsync(CancellationToken ct) =>
        _pharmacyId ??= LoadPharmacyIdAsync(ct);

    private async Task<int?> LoadPharmacyIdAsync(CancellationToken ct)
    {
        // No logged-in user (anonymous endpoint, background job): no pharmacy, and no query.
        if (UserId is not { } userId)
            return null;

        // SELECT TOP 1 PharmacyId FROM Users WHERE Id = @userId — only one column, read-only (AsNoTracking).
        // Users.PharmacyId is int?, so a missing row and "no pharmacy" both give null. A missing or disabled user
        // never gets this far anyway: the JWT check in Market.API (OnTokenValidated) rejects the request first.
        return await db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.PharmacyId)
            .FirstOrDefaultAsync(ct);
    }
}
