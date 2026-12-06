using FluentValidation.Results;
using Market.Application.Modules.Employees.Common;

namespace Market.Application.Modules.Employees.Commands.Update;

/// <summary>
/// Polica (#8): updates an employee's name, email, role and pharmacy. The password and the active flag are not
/// touched here (see the remarks on <see cref="UpdateEmployeeCommand"/>).
/// </summary>
public sealed class UpdateEmployeeCommandHandler(IAppDbContext ctx, IAppCurrentUser currentUser)
    : IRequestHandler<UpdateEmployeeCommand, Unit>
{
    public async Task<Unit> Handle(UpdateEmployeeCommand request, CancellationToken ct)
    {
        // Defense in depth, as in CreateEmployeeCommandHandler.
        if (!currentUser.IsAdmin)
            throw new MarketForbiddenException("Samo administrator može mijenjati zaposlene.");

        // TRACKING query: EF remembers the loaded values, so SaveChangesAsync writes only the changed columns.
        var user = await ctx.Users
            .FirstOrDefaultAsync(x => x.Id == request.Id, ct)
            ?? throw new MarketNotFoundException($"Zaposleni (ID={request.Id}) nije pronađen.");

        var email = EmployeeRuleChecks.NormalizeEmail(request.Email);
        var pharmacyId = request.PharmacyId; // null for an administrator (validator)
        var failures = new List<ValidationFailure>();

        // An administrator cannot take away their own admin role. Together with "cannot deactivate your own account"
        // (SetEmployeeActiveCommandHandler), this keeps at least one active administrator in the chain: whoever
        // makes the change is an administrator, and stays one.
        if (request.Id == currentUser.UserId && request.Role != UserRole.Administrator)
        {
            failures.Add(new ValidationFailure(nameof(UpdateEmployeeCommand.Role),
                "Ne možete sebi ukloniti ulogu administratora."));
        }

        // Same email rule as on create, but this user is excluded, so saving an unchanged email is not a "duplicate".
        if (await ctx.IsEmailTakenAsync(email, exceptUserId: user.Id, ct))
        {
            failures.Add(new ValidationFailure(nameof(UpdateEmployeeCommand.Email),
                $"Korisnik sa emailom \"{email}\" već postoji."));
        }

        if (pharmacyId is not null)
        {
            // "The pharmacy must be active" is a rule about ASSIGNING a pharmacy, so it runs only when the pharmacy
            // changes. If this employee's pharmacy was deactivated later, the admin can still fix their name.
            var pharmacyProblem = pharmacyId != user.PharmacyId
                ? await ctx.FindPharmacyProblemAsync(pharmacyId.Value, ct)
                : null;

            if (pharmacyProblem is not null)
            {
                failures.Add(new ValidationFailure(nameof(UpdateEmployeeCommand.PharmacyId), pharmacyProblem));
            }
            // One active manager per pharmacy: only an ACTIVE manager counts (same filter as the unique index), and
            // this user is excluded, so a manager can be saved again in their own pharmacy.
            else if (request.Role == UserRole.Manager && user.IsEnabled &&
                     await ctx.FindOtherActiveManagerAsync(pharmacyId.Value, exceptUserId: user.Id, ct) is { } managerName)
            {
                failures.Add(new ValidationFailure(nameof(UpdateEmployeeCommand.PharmacyId),
                    $"Ova apoteka već ima aktivnog voditelja ({managerName})."));
            }
        }

        if (failures.Count != 0)
            throw new ValidationException(failures);

        // The role is in the JWT (claims is_admin / is_manager / is_employee), so a changed role must reach the token.
        // TokenVersion++ makes every access token this user already has invalid ("ver" claim, checked on each
        // request in Market.API DependencyInjection). Their next request gets 401, the Angular authInterceptor
        // refreshes the token without them noticing, and the new token carries the new role.
        // The pharmacy needs nothing like this: it is not in the token (IAppCurrentUser.GetPharmacyIdAsync reads it
        // from the database on every request).
        if (user.Role != request.Role)
            user.TokenVersion++;

        user.Firstname = request.Firstname.Trim();
        user.Lastname = request.Lastname.Trim();
        user.Email = email;
        user.SetRole(request.Role);
        user.PharmacyId = pharmacyId;

        // ModifiedAtUtc is set by DatabaseContext.ApplyAuditAndSoftDelete. Unique indexes are the last guard (409).
        await ctx.SaveChangesAsync(ct);

        return Unit.Value;
    }
}
