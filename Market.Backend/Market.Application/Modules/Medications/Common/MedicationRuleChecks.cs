using FluentValidation.Results;

namespace Market.Application.Modules.Medications.Common;

/// <summary>
/// Polica (#10): the medication rules that need the database, shared by the create and update handlers, plus the one
/// normalization both the validator and the handlers use.
/// </summary>
public static class MedicationRuleChecks
{
    /// <summary>
    /// The form in which an ATC code is validated, stored and searched: trimmed and UPPERCASE ("n02be01 " → "N02BE01").
    /// One function for all three, so they can never disagree. null-safe, because the validator calls it on any input.
    /// </summary>
    public static string NormalizeAtcCode(string? atcCode) => (atcCode ?? string.Empty).Trim().ToUpperInvariant();

    /// <summary>
    /// Database rules for a medication about to be saved; returns every failure, so the form can show them all at once.
    /// <list type="bullet">
    /// <item>the manufacturer and the dosage form exist (field errors on manufacturerId / dosageFormId);</item>
    /// <item>no OTHER medication (not <paramref name="exceptMedicationId"/>) has the same name + strength + pack size
    /// from the same manufacturer, the business key of issue #10 (field error on name).</item>
    /// </list>
    /// </summary>
    /// <remarks>
    /// The foreign keys would also reject an unknown manufacturer, but only at SaveChanges, as a 409 the form cannot
    /// place under a field. Name and strength are compared in lowercase: SQL Server's collation (and the unique index)
    /// ignores letter case anyway, and ToLower() makes the InMemory test database behave the same way.
    /// </remarks>
    public static async Task<List<ValidationFailure>> CheckMedicationRulesAsync(
        this IAppDbContext ctx,
        IMedicationFields request,
        int? exceptMedicationId,
        CancellationToken ct)
    {
        var failures = new List<ValidationFailure>();

        if (!await ctx.Manufacturers.AnyAsync(x => x.Id == request.ManufacturerId, ct))
        {
            failures.Add(new ValidationFailure(nameof(IMedicationFields.ManufacturerId), "Odabrani proizvođač ne postoji."));
        }

        if (!await ctx.DosageForms.AnyAsync(x => x.Id == request.DosageFormId, ct))
        {
            failures.Add(new ValidationFailure(nameof(IMedicationFields.DosageFormId), "Odabrani farmaceutski oblik ne postoji."));
        }

        var name = request.Name.Trim().ToLower();
        var strength = request.Strength.Trim().ToLower();

        var duplicate = await ctx.Medications.AnyAsync(x =>
            x.Id != exceptMedicationId &&
            x.Name.ToLower() == name &&
            x.Strength.ToLower() == strength &&
            x.PackSize == request.PackSize &&
            x.ManufacturerId == request.ManufacturerId, ct);

        if (duplicate)
        {
            // On "name": the field the user most likely has to change. The message names all four parts of the key.
            failures.Add(new ValidationFailure(nameof(IMedicationFields.Name),
                "Lijek sa istim nazivom, jačinom i pakovanjem ovog proizvođača već postoji."));
        }

        return failures;
    }
}
