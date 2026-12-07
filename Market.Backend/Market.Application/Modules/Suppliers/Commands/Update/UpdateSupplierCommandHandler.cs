using FluentValidation.Results;
using Market.Application.Modules.Suppliers.Common;

namespace Market.Application.Modules.Suppliers.Commands.Update;

/// <summary>
/// Polica (#9): updates a supplier's name, JIB, contact data and city. IsActive is not touched here
/// (see the remark on <see cref="UpdateSupplierCommand"/>).
/// </summary>
public sealed class UpdateSupplierCommandHandler(IAppDbContext ctx, IAppCurrentUser currentUser)
    : IRequestHandler<UpdateSupplierCommand, Unit>
{
    public async Task<Unit> Handle(UpdateSupplierCommand request, CancellationToken ct)
    {
        // Defense in depth, as in CreateSupplierCommandHandler.
        if (!currentUser.IsAdmin)
            throw new MarketForbiddenException("Samo administrator može mijenjati dobavljače.");

        // TRACKING query: EF remembers the loaded values, so SaveChangesAsync writes only the changed columns.
        var supplier = await ctx.Suppliers
            .FirstOrDefaultAsync(x => x.Id == request.Id, ct)
            ?? throw new MarketNotFoundException($"Dobavljač (ID={request.Id}) nije pronađen.");

        var failures = new List<ValidationFailure>();

        // Same rule as on create, but this supplier is excluded; otherwise saving without changing the JIB would
        // report the supplier as a duplicate of itself. (The same exclusion is the excludeId of the live check.)
        if (await ctx.IsTaxNumberTakenAsync(request.TaxNumber, exceptSupplierId: supplier.Id, ct))
        {
            failures.Add(new ValidationFailure(nameof(UpdateSupplierCommand.TaxNumber),
                $"Dobavljač sa JIB-om {request.TaxNumber} već postoji."));
        }

        if (!await ctx.Cities.AnyAsync(x => x.Id == request.CityId, ct))
        {
            failures.Add(new ValidationFailure(nameof(UpdateSupplierCommand.CityId), "Odabrani grad ne postoji."));
        }

        if (failures.Count != 0)
            throw new ValidationException(failures);

        supplier.Name = request.Name.Trim();
        supplier.TaxNumber = request.TaxNumber;
        supplier.Email = request.Email.Trim();
        supplier.Phone = request.Phone.Trim();
        supplier.Address = request.Address.Trim();
        supplier.CityId = request.CityId;

        // ModifiedAtUtc is set by DatabaseContext.ApplyAuditAndSoftDelete. The unique index is the last guard (409).
        await ctx.SaveChangesAsync(ct);

        return Unit.Value;
    }
}
