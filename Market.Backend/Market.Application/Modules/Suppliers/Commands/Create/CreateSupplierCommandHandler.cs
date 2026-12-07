using FluentValidation.Results;
using Market.Application.Modules.Suppliers.Common;

namespace Market.Application.Modules.Suppliers.Commands.Create;

/// <summary>
/// Polica (#9): creates a supplier. Runs after <see cref="CreateSupplierCommandValidator"/> has accepted the format.
/// </summary>
public sealed class CreateSupplierCommandHandler(IAppDbContext ctx, IAppCurrentUser currentUser)
    : IRequestHandler<CreateSupplierCommand, int>
{
    public async Task<int> Handle(CreateSupplierCommand request, CancellationToken ct)
    {
        // Defense in depth: the endpoint already has the "Admin" policy, the handler checks the role again.
        if (!currentUser.IsAdmin)
            throw new MarketForbiddenException("Samo administrator može dodavati dobavljače.");

        // Both database rules are checked before throwing, so the form can show both errors at once.
        var failures = new List<ValidationFailure>();

        // The API's own uniqueness check. The Angular form already asked GET tax-number-available while the user was
        // typing, but that is only a convenience: the API can be called without the form (Swagger, Postman), and
        // another admin may take the same JIB between the live check and Save. So the rule is checked again here.
        // A FIELD error (400 on "taxNumber") instead of a 409, so the form shows it under the JIB field.
        if (await ctx.IsTaxNumberTakenAsync(request.TaxNumber, exceptSupplierId: null, ct))
        {
            failures.Add(new ValidationFailure(nameof(CreateSupplierCommand.TaxNumber),
                $"Dobavljač sa JIB-om {request.TaxNumber} već postoji."));
        }

        // The FK would reject an unknown CityId too, but only at SaveChanges, as a 409 the form cannot place.
        if (!await ctx.Cities.AnyAsync(x => x.Id == request.CityId, ct))
        {
            failures.Add(new ValidationFailure(nameof(CreateSupplierCommand.CityId), "Odabrani grad ne postoji."));
        }

        if (failures.Count != 0)
            throw new ValidationException(failures);

        var supplier = new SupplierEntity
        {
            Name = request.Name.Trim(),
            TaxNumber = request.TaxNumber, // digits only (validator), nothing to trim
            Email = request.Email.Trim(),
            Phone = request.Phone.Trim(),
            Address = request.Address.Trim(),
            CityId = request.CityId,
            IsActive = true // a new supplier is active; see SupplierEntity.IsActive
        };

        // CreatedAtUtc and IsDeleted are filled in by DatabaseContext.ApplyAuditAndSoftDelete on save.
        // Two admins saving the same JIB at the same moment: the unique index rejects the second INSERT → 409.
        ctx.Suppliers.Add(supplier);
        await ctx.SaveChangesAsync(ct);

        return supplier.Id;
    }
}
