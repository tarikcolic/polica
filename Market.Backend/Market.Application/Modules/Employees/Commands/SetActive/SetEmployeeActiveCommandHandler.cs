using Market.Application.Modules.Auth.Common;
using Market.Application.Modules.Employees.Common;

namespace Market.Application.Modules.Employees.Commands.SetActive;

/// <summary>
/// Polica (#8): sets MarketUserEntity.IsEnabled (the "active" flag of the employee screen).
/// </summary>
/// <remarks>
/// Both rules here are about the CURRENT state of the data, not about a form field, so they throw
/// MarketBusinessRuleException → 409, which the list shows as a snackbar.
/// </remarks>
public sealed class SetEmployeeActiveCommandHandler(
    IAppDbContext ctx,
    IAppCurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<SetEmployeeActiveCommand, Unit>
{
    public async Task<Unit> Handle(SetEmployeeActiveCommand request, CancellationToken ct)
    {
        // Defense in depth, as in CreateEmployeeCommandHandler.
        if (!currentUser.IsAdmin)
            throw new MarketForbiddenException("Samo administrator može aktivirati i deaktivirati zaposlene.");

        // TRACKING query: IsEnabled and TokenVersion are changed below.
        var user = await ctx.Users
            .FirstOrDefaultAsync(x => x.Id == request.Id, ct)
            ?? throw new MarketNotFoundException($"Zaposleni (ID={request.Id}) nije pronađen.");

        // Already in the requested state (double click, two admins at once) → nothing to do, not an error.
        if (user.IsEnabled == request.IsActive)
            return Unit.Value;

        if (!request.IsActive)
        {
            // Business rule of #8: an administrator cannot deactivate their own account. Otherwise the last
            // administrator could lock everyone out of the employee screen, with no one left to undo it.
            if (user.Id == currentUser.UserId)
            {
                throw new MarketBusinessRuleException("employee.self_deactivation",
                    "Ne možete deaktivirati vlastiti nalog.");
            }

            user.IsEnabled = false;

            // Log the employee out everywhere (the starter's helper, also used after a password change): every
            // refresh token is revoked and deleted, and TokenVersion++ rejects the access tokens they still hold.
            // IsEnabled = false alone would already block login, refresh and every request; revoking the sessions
            // also means that if the account is activated again later, the old sessions do not come back to life:
            // the employee has to log in again.
            await ctx.RevokeAllSessionsAsync(user, timeProvider.GetUtcNow().UtcDateTime, ct);
        }
        else
        {
            // Activating a manager makes them an ACTIVE manager again, so the "one active manager per pharmacy" rule
            // applies here too (while they were inactive, another manager may have been assigned to the pharmacy).
            if (user.IsManager && user.PharmacyId is { } pharmacyId &&
                await ctx.FindOtherActiveManagerAsync(pharmacyId, exceptUserId: user.Id, ct) is { } managerName)
            {
                throw new MarketBusinessRuleException("employee.manager_exists",
                    $"Apoteka već ima aktivnog voditelja ({managerName}). Prvo njega deaktivirajte ili mu promijenite apoteku.");
            }

            user.IsEnabled = true;
        }

        // One SaveChangesAsync: the flag, the revoked refresh tokens and TokenVersion are saved together.
        // ModifiedAtUtc is set by DatabaseContext.ApplyAuditAndSoftDelete.
        await ctx.SaveChangesAsync(ct);

        return Unit.Value;
    }
}
