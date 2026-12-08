namespace Market.Application.Modules.Pharmacies.Commands.SetActive;

/// <summary>
/// Polica (#7): sets PharmacyEntity.IsActive. An inactive pharmacy keeps all its data, but the lookup
/// (GetPharmaciesLookupQuery) no longer offers it in dropdowns.
/// </summary>
public sealed class SetPharmacyActiveCommandHandler(IAppDbContext ctx, IAppCurrentUser currentUser)
    : IRequestHandler<SetPharmacyActiveCommand, Unit>
{
    public async Task<Unit> Handle(SetPharmacyActiveCommand request, CancellationToken ct)
    {
        // Defense in depth, as in CreatePharmacyCommandHandler.
        if (!currentUser.IsAdmin)
            throw new MarketForbiddenException("Samo administrator može aktivirati i deaktivirati apoteke.");

        var pharmacy = await ctx.Pharmacies
            .FirstOrDefaultAsync(x => x.Id == request.Id, ct)
            ?? throw new MarketNotFoundException($"Apoteka (ID={request.Id}) nije pronađena.");

        // Already in the requested state (e.g. a double click, or two admins at once) → nothing to do.
        // Not an error: the result the caller wanted is already true.
        if (pharmacy.IsActive == request.IsActive)
            return Unit.Value;

        // Polica (#13): deferred rule from issue #7. Deactivation is blocked while the pharmacy holds stock (any
        // StockItem with Quantity > 0): those packs must first be dispensed, transferred (#18/#19) or written off (#20),
        // otherwise they would sit in a pharmacy that no screen offers anymore. Activation is never blocked.
        if (!request.IsActive && await ctx.StockItems.AnyAsync(x => x.PharmacyId == pharmacy.Id && x.Quantity > 0, ct))
        {
            throw new MarketBusinessRuleException("pharmacy.deactivate.hasStock",
                $"Apoteka {pharmacy.Code} se ne može deaktivirati dok ima zalihe. " +
                "Zalihe se prvo moraju izdati, prebaciti u drugu apoteku ili otpisati.");
        }

        pharmacy.IsActive = request.IsActive;

        // ModifiedAtUtc is set by DatabaseContext.ApplyAuditAndSoftDelete.
        await ctx.SaveChangesAsync(ct);

        return Unit.Value;
    }
}
