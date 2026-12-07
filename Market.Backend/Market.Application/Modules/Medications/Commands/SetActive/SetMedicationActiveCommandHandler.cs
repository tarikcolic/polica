namespace Market.Application.Modules.Medications.Commands.SetActive;

/// <summary>
/// Polica (#10): sets MedicationEntity.IsActive. An inactive medication stays in the catalog (and in every document
/// that already uses it), but the autocomplete search (SearchMedicationsQuery) no longer offers it, so it cannot be
/// put on a new purchase order line (#12) or dispensed (#15).
/// </summary>
/// <remarks>
/// This is the only way to take a medication out of use: there is no delete. Issue #10's rule "a medication referenced
/// by a batch cannot be deleted, only deactivated" therefore holds by design from #13 on, when batches arrive.
/// </remarks>
public sealed class SetMedicationActiveCommandHandler(IAppDbContext ctx, IAppCurrentUser currentUser)
    : IRequestHandler<SetMedicationActiveCommand, Unit>
{
    public async Task<Unit> Handle(SetMedicationActiveCommand request, CancellationToken ct)
    {
        // Defense in depth: the endpoints have the "Admin" policy too.
        if (!currentUser.IsAdmin)
            throw new MarketForbiddenException("Samo administrator može aktivirati i deaktivirati lijekove.");

        var medication = await ctx.Medications
            .FirstOrDefaultAsync(x => x.Id == request.Id, ct)
            ?? throw new MarketNotFoundException($"Lijek (ID={request.Id}) nije pronađen.");

        // Already in the requested state (double click, two admins at once) → nothing to do, not an error.
        if (medication.IsActive == request.IsActive)
            return Unit.Value;

        medication.IsActive = request.IsActive;

        // ModifiedAtUtc is set by DatabaseContext.ApplyAuditAndSoftDelete.
        await ctx.SaveChangesAsync(ct);

        return Unit.Value;
    }
}
