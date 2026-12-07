using Market.Application.Modules.Medications.Common;

namespace Market.Application.Modules.Medications.Commands.Create;

/// <summary>
/// Polica (#10): adds a medication to the catalog. Runs after <see cref="CreateMedicationCommandValidator"/>.
/// </summary>
public sealed class CreateMedicationCommandHandler(IAppDbContext ctx, IAppCurrentUser currentUser)
    : IRequestHandler<CreateMedicationCommand, int>
{
    public async Task<int> Handle(CreateMedicationCommand request, CancellationToken ct)
    {
        // Defense in depth: the endpoint has the "Admin" policy, the handler checks the role again.
        if (!currentUser.IsAdmin)
            throw new MarketForbiddenException("Samo administrator može dodavati lijekove.");

        // Existing manufacturer and dosage form, no duplicate (name + strength + pack + manufacturer).
        // exceptMedicationId: null → on create no medication is excluded.
        var failures = await ctx.CheckMedicationRulesAsync(request, exceptMedicationId: null, ct);
        if (failures.Count != 0)
            throw new ValidationException(failures);

        var medication = new MedicationEntity
        {
            Name = request.Name.Trim(),
            AtcCode = MedicationRuleChecks.NormalizeAtcCode(request.AtcCode), // "n02be01" → "N02BE01"
            Strength = request.Strength.Trim(),
            PackSize = request.PackSize,
            IsPrescriptionOnly = request.IsPrescriptionOnly,
            MinStockLevel = request.MinStockLevel,
            ManufacturerId = request.ManufacturerId,
            DosageFormId = request.DosageFormId,
            IsActive = true // a new medication is active; see MedicationEntity.IsActive
        };

        // CreatedAtUtc and IsDeleted are filled in by DatabaseContext.ApplyAuditAndSoftDelete on save.
        // Two admins adding the same medication at once: the unique index rejects the second INSERT → 409.
        ctx.Medications.Add(medication);
        await ctx.SaveChangesAsync(ct);

        return medication.Id;
    }
}
