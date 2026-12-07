using Market.Application.Modules.Medications.Common;

namespace Market.Application.Modules.Medications.Commands.Update;

/// <summary>
/// Polica (#10): updates a medication's data. IsActive is not touched here (see <see cref="UpdateMedicationCommand"/>).
/// </summary>
public sealed class UpdateMedicationCommandHandler(IAppDbContext ctx, IAppCurrentUser currentUser)
    : IRequestHandler<UpdateMedicationCommand, Unit>
{
    public async Task<Unit> Handle(UpdateMedicationCommand request, CancellationToken ct)
    {
        // Defense in depth, as in CreateMedicationCommandHandler.
        if (!currentUser.IsAdmin)
            throw new MarketForbiddenException("Samo administrator može mijenjati lijekove.");

        // TRACKING query: EF remembers the loaded values, so SaveChangesAsync writes only the changed columns.
        var medication = await ctx.Medications
            .FirstOrDefaultAsync(x => x.Id == request.Id, ct)
            ?? throw new MarketNotFoundException($"Lijek (ID={request.Id}) nije pronađen.");

        // Same rules as on create; this medication is excluded from the duplicate check, so saving it without
        // changing the name, strength, pack or manufacturer does not report it as a duplicate of itself.
        var failures = await ctx.CheckMedicationRulesAsync(request, exceptMedicationId: medication.Id, ct);
        if (failures.Count != 0)
            throw new ValidationException(failures);

        medication.Name = request.Name.Trim();
        medication.AtcCode = MedicationRuleChecks.NormalizeAtcCode(request.AtcCode);
        medication.Strength = request.Strength.Trim();
        medication.PackSize = request.PackSize;
        medication.IsPrescriptionOnly = request.IsPrescriptionOnly;
        medication.MinStockLevel = request.MinStockLevel;
        medication.ManufacturerId = request.ManufacturerId;
        medication.DosageFormId = request.DosageFormId;

        // ModifiedAtUtc is set by DatabaseContext.ApplyAuditAndSoftDelete. The unique index is the last guard (409).
        await ctx.SaveChangesAsync(ct);

        return Unit.Value;
    }
}
