using FluentValidation.Results;

namespace Market.Application.Modules.Dispensing.Common;

/// <summary>
/// Polica (#15): runs the FEFO allocator (Domain) for every requested line on the pharmacy's current stock. Shared by
/// the allocation preview and the create handler, so "which lots will be used" is computed by the SAME code in both
/// places (issue #15: "allocation preview endpoint, same allocator, no save").
/// </summary>
/// <remarks>
/// Flow of <see cref="PlanAsync"/>:
/// <list type="number">
/// <item>ONE query for the requested medications (name, strength, prescription-only, active);</item>
/// <item>ONE query for the pharmacy's stock items of those medications, with their Batch (expiry, lot, recalled);</item>
/// <item>per line, in memory: turn the medication's stock items into FefoCandidates and call
/// <see cref="FefoAllocator.Allocate"/>.</item>
/// </list>
/// Two queries in total, whatever the number of lines (not one query per line).
/// The stock query does NOT filter out expired or recalled batches: deciding what is usable is the allocator's job, in
/// one place that the unit tests cover (FefoAllocator.IsUsable). Loading a few expired rows costs nothing.
///
/// What it does NOT decide: whether a not-covered line is an error. The preview shows it ("dostupno 7") with 200; the
/// create handler turns it into a 400. Likewise the prescription rule needs the dispense type, which only the create
/// command has.
/// </remarks>
public static class DispenseAllocation
{
    /// <summary>
    /// Allocates every line of <paramref name="lines"/> on the stock of <paramref name="pharmacyId"/>.
    /// </summary>
    /// <param name="ctx">The database.</param>
    /// <param name="pharmacyId">The current user's own pharmacy (never from the request).</param>
    /// <param name="lines">The validated lines (at least one, each medication once, quantity &gt; 0).</param>
    /// <param name="today">Today in Sarajevo, for "expired".</param>
    /// <param name="forUpdate">
    /// true (create): the stock items are loaded TRACKED, because the handler decrements them and saves; EF Core also
    /// remembers each row's RowVersion, which makes the UPDATE fail if another dispense changed the row meanwhile.
    /// false (preview): AsNoTracking, read-only.
    /// </param>
    /// <param name="ct">Cancellation token of the request.</param>
    public static async Task<DispensePlan> PlanAsync(
        this IAppDbContext ctx,
        int pharmacyId,
        IReadOnlyList<DispenseLineInput> lines,
        DateOnly today,
        bool forUpdate,
        CancellationToken ct)
    {
        var failures = new List<ValidationFailure>();

        // 1) The requested medications in ONE query (WHERE Id IN (...)), as a dictionary by Id for the loop below.
        var medicationIds = lines.Select(x => x.MedicationId).Distinct().ToList();
        var medications = await ctx.Medications
            .AsNoTracking()
            .Where(x => medicationIds.Contains(x.Id))
            .Select(x => new { x.Id, x.Name, x.Strength, x.AtcCode, x.IsPrescriptionOnly, x.IsActive })
            .ToDictionaryAsync(x => x.Id, ct);

        // 2) The pharmacy's stock items of these medications that have packs, with their batch, in ONE query
        //    (StockItems JOIN Batches WHERE PharmacyId = @p AND Quantity > 0 AND MedicationId IN (...)).
        //    Only THIS pharmacy: the pharmacist dispenses from their own shelves, never from another pharmacy's.
        var stockQuery = ctx.StockItems
            .Include(x => x.Batch)
            .Where(x => x.PharmacyId == pharmacyId && x.Quantity > 0 && medicationIds.Contains(x.Batch.MedicationId));

        if (!forUpdate)
            stockQuery = stockQuery.AsNoTracking();

        var stockItems = await stockQuery.ToListAsync(ct);

        // 3) One allocation per line.
        var planned = new List<DispenseLinePlan>();

        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var path = $"{nameof(IDispenseLines.Lines)}[{i}].{nameof(DispenseLineInput.MedicationId)}";

            // The autocomplete offers only active medications with stock, but the request can be sent by hand (or the
            // administrator deactivated the medication meanwhile), so the rule is checked here too.
            if (!medications.TryGetValue(line.MedicationId, out var medication))
            {
                failures.Add(new ValidationFailure(path, "Odabrani lijek ne postoji."));
                continue;
            }

            // MedicationEntity (#10): a deactivated medication is no longer offered for dispensing.
            if (!medication.IsActive)
            {
                failures.Add(new ValidationFailure(path,
                    $"Lijek {medication.Name} {medication.Strength} je deaktiviran i ne može se izdati."));
                continue;
            }

            // The stock items of THIS medication as plain values for the Domain allocator (it knows nothing about EF).
            var candidates = stockItems
                .Where(x => x.Batch.MedicationId == line.MedicationId)
                .Select(x => new FefoCandidate(x.Id, x.Batch.ExpiryDate, x.Batch.LotNumber, x.Batch.IsRecalled, x.Quantity));

            planned.Add(new DispenseLinePlan
            {
                Index = i,
                Line = line,
                Medication = new DispenseMedication(
                    medication.Id, medication.Name, medication.Strength, medication.AtcCode, medication.IsPrescriptionOnly),
                Allocation = FefoAllocator.Allocate(candidates, line.Quantity, today)
            });
        }

        return new DispensePlan
        {
            Lines = planned,
            Failures = failures,
            // By Id: an allocation names its stock item only by Id; the handlers look the entity up here (lot, expiry,
            // shelf location for the preview; the tracked entity to decrement for the create).
            StockItems = stockItems.ToDictionary(x => x.Id)
        };
    }
}

/// <summary>Polica (#15): the medication fields a dispense line needs (for messages, the Rp. rule and the preview).</summary>
public sealed record DispenseMedication(int Id, string Name, string Strength, string AtcCode, bool IsPrescriptionOnly);

/// <summary>Polica (#15): the allocation of one requested line.</summary>
public sealed class DispenseLinePlan
{
    /// <summary>Position of the line in the request, for field error paths such as "Lines[2].Quantity".</summary>
    public required int Index { get; init; }

    /// <summary>The requested line (medication and packs).</summary>
    public required DispenseLineInput Line { get; init; }

    /// <summary>The requested medication.</summary>
    public required DispenseMedication Medication { get; init; }

    /// <summary>The FEFO result: the allocations, or a failure with the available quantity.</summary>
    public required FefoResult Allocation { get; init; }
}

/// <summary>Polica (#15): the result of <see cref="DispenseAllocation.PlanAsync"/>.</summary>
public sealed class DispensePlan
{
    /// <summary>One entry per line whose medication exists and is active (lines with a medication problem are left out).</summary>
    public required List<DispenseLinePlan> Lines { get; init; }

    /// <summary>Field errors for unknown or deactivated medications; empty = all lines could be allocated.</summary>
    public required List<ValidationFailure> Failures { get; init; }

    /// <summary>The loaded stock items (with Batch) by Id.</summary>
    public required Dictionary<int, StockItemEntity> StockItems { get; init; }
}
