namespace Market.Application.Modules.CodeLists.Manufacturers.Commands.Delete;

/// <summary>
/// Polica (#6): deletes a manufacturer (soft delete).
/// </summary>
public sealed class DeleteManufacturerCommandHandler(IAppDbContext ctx, IAppCurrentUser currentUser)
    : IRequestHandler<DeleteManufacturerCommand, Unit>
{
    public async Task<Unit> Handle(DeleteManufacturerCommand request, CancellationToken ct)
    {
        // Defense in depth, as in CreateManufacturerCommandHandler.
        if (!currentUser.IsAdmin)
            throw new MarketForbiddenException("Samo administrator može brisati proizvođače.");

        var manufacturer = await ctx.Manufacturers
            .FirstOrDefaultAsync(x => x.Id == request.Id, ct)
            ?? throw new MarketNotFoundException($"Proizvođač (ID={request.Id}) nije pronađen.");

        // In-use check (#10): a manufacturer that a medication still uses must not be deleted, or the catalog would
        // show medications whose manufacturer has disappeared. It has to be checked in code: a soft delete is an
        // UPDATE (IsDeleted = 1), not a DELETE, so the foreign key (Restrict) in the database would never stop it.
        // Inactive medications count too: they are still in the catalog and in old documents.
        // 409 (business rule about the current data, see ValidationBehavior), not a 400: there is no form field the
        // user could correct. The code list screen shows the message in a snackbar.
        var medicationCount = await ctx.Medications.CountAsync(x => x.ManufacturerId == manufacturer.Id, ct);
        if (medicationCount > 0)
        {
            throw new MarketBusinessRuleException("codelist.in_use",
                $"Proizvođač \"{manufacturer.Name}\" se koristi kod {medicationCount} lijek(ova) i ne može se obrisati.");
        }

        // Remove() marks the entity as Deleted; DatabaseContext.ApplyAuditAndSoftDelete turns that into
        // IsDeleted = 1 + ModifiedAtUtc, so the row stays in the table and the global filter hides it.
        ctx.Manufacturers.Remove(manufacturer);
        await ctx.SaveChangesAsync(ct);

        return Unit.Value;
    }
}
