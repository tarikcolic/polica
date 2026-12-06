using FluentValidation.Results;
using Market.Application.Modules.Employees.Common;

namespace Market.Application.Modules.Employees.Commands.Create;

/// <summary>
/// Polica (#8): creates an employee account (a row in the starter's Users table). Runs after
/// <see cref="CreateEmployeeCommandValidator"/> has accepted the format.
/// </summary>
public sealed class CreateEmployeeCommandHandler(
    IAppDbContext ctx,
    IAppCurrentUser currentUser,
    IPasswordHasher<MarketUserEntity> hasher)
    : IRequestHandler<CreateEmployeeCommand, int>
{
    public async Task<int> Handle(CreateEmployeeCommand request, CancellationToken ct)
    {
        // Defense in depth: the controller already has the "Admin" policy, the handler checks the role again.
        if (!currentUser.IsAdmin)
            throw new MarketForbiddenException("Samo administrator može dodavati zaposlene.");

        var email = EmployeeRuleChecks.NormalizeEmail(request.Email);

        // The validator guarantees: administrator → PharmacyId is null; manager/pharmacist → PharmacyId has a value.
        var pharmacyId = request.PharmacyId;

        // All database rules are checked before throwing, so the form can show every error at once.
        // They are FIELD errors (400 on "email" / "pharmacyId"), so the Angular form places them under the field
        // (applyServerErrors), the same approach as the duplicate pharmacy code in #7.
        var failures = new List<ValidationFailure>();

        if (await ctx.IsEmailTakenAsync(email, exceptUserId: null, ct))
        {
            failures.Add(new ValidationFailure(nameof(CreateEmployeeCommand.Email),
                $"Korisnik sa emailom \"{email}\" već postoji."));
        }

        if (pharmacyId is not null)
        {
            // The pharmacy must exist and be active (an inactive one is not offered in the dropdown either).
            var pharmacyProblem = await ctx.FindPharmacyProblemAsync(pharmacyId.Value, ct);
            if (pharmacyProblem is not null)
            {
                failures.Add(new ValidationFailure(nameof(CreateEmployeeCommand.PharmacyId), pharmacyProblem));
            }
            // A new account is active, so a new manager would be a second ACTIVE manager if the pharmacy has one.
            else if (request.Role == UserRole.Manager &&
                     await ctx.FindOtherActiveManagerAsync(pharmacyId.Value, exceptUserId: null, ct) is { } managerName)
            {
                failures.Add(new ValidationFailure(nameof(CreateEmployeeCommand.PharmacyId),
                    $"Ova apoteka već ima aktivnog voditelja ({managerName})."));
            }
        }

        if (failures.Count != 0)
            throw new ValidationException(failures);

        var user = new MarketUserEntity
        {
            Firstname = request.Firstname.Trim(),
            Lastname = request.Lastname.Trim(),
            Email = email,
            PharmacyId = pharmacyId,
            IsEnabled = true // a new account can log in right away
        };

        // Sets exactly one of IsAdmin / IsManager / IsEmployee (the only place that writes them, see MarketUserEntity).
        user.SetRole(request.Role);

        // The starter's PasswordHasher (PBKDF2 with a random salt); the same one LoginCommandHandler verifies with.
        user.PasswordHash = hasher.HashPassword(user, request.Password);

        // CreatedAtUtc and IsDeleted are filled in by DatabaseContext.ApplyAuditAndSoftDelete on save.
        // If another admin saved the same email or a second manager at the same moment, the unique indexes reject
        // this INSERT → DbUpdateException → 409 (MarketExceptionHandler).
        ctx.Users.Add(user);
        await ctx.SaveChangesAsync(ct);

        return user.Id;
    }
}
