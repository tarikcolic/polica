namespace Market.Domain.Entities.Stock;

/// <summary>
/// Polica (#15): the FEFO allocator (First Expired, First Out): decides from WHICH batches a requested number of packs
/// of one medication is taken, so the packs that expire first leave the shelf first.
/// </summary>
/// <remarks>
/// A pure function, like <see cref="StockCost"/> and <see cref="ExpiryAlertRules"/>: no database, no EF Core, no clock.
/// The caller passes the pharmacy's stock items of ONE medication as plain <see cref="FefoCandidate"/> values and
/// "today"; the result says which stock item gives how many packs. Because of that, the four required unit tests
/// (FefoAllocatorUnitTests) can check it with hand-made batches and a fixed date.
///
/// Who uses it (Market.Application, Modules/Dispensing/Common/DispenseAllocation):
/// <list type="bullet">
/// <item>the allocation PREVIEW (POST api/dispenses/preview): shows the pharmacist which lots will be used;</item>
/// <item>CREATE (POST api/dispenses): the same call again on fresh data, then the stock items are decremented.</item>
/// </list>
/// The pharmacist never picks a batch: the user only says "3 packs of Paracetamol", this class picks the lots.
///
/// Example, today 09.12.2026., request 5 packs:
/// <code>
/// lot B7  expires 01.11.2026.   4 packs   → skipped (expired)
/// lot C2  expires 15.01.2027.   2 packs   → take 2  (earliest usable expiry)
/// lot A1  expires 30.06.2027.  10 packs   → take 3  (the rest of the request)
/// lot Z9  expires 31.12.2028.   6 packs   → not needed
/// result: [(C2, 2), (A1, 3)]
/// </code>
/// </remarks>
public static class FefoAllocator
{
    /// <summary>
    /// May packs of this batch be dispensed today? Not recalled (#13, IsRecalled) and NOT EXPIRED, where expired means
    /// "expiry day is today or earlier", i.e. usable = <c>ExpiryDate &gt; today</c>.
    /// </summary>
    /// <remarks>
    /// Issue #15 literally says "exclude ExpiryDate &lt; today", which would still allow a batch expiring TODAY. The
    /// project already treats that batch as expired everywhere else: the red "Istekla" badge of the stock overview
    /// (ExpiryAlertRules.GetLevel: days left ≤ 0 → Expired) and the low stock list (#14, which counts only
    /// <c>ExpiryDate &gt; today</c>). So the allocator uses the same rule (decision confirmed for #15); otherwise the
    /// pharmacist could dispense a lot that the screen next to them shows as expired. It is also the safer choice for
    /// the patient, who takes the medication after today.
    /// The SQL queries that must agree with it (the autocomplete's available quantity, SearchDispensableMedications)
    /// write the same condition, because SQL cannot call a C# method.
    /// </remarks>
    public static bool IsUsable(DateOnly expiryDate, bool isRecalled, DateOnly today) =>
        !isRecalled && expiryDate > today;

    /// <summary>
    /// Allocates <paramref name="requestedQuantity"/> packs to the given batches by FEFO (rules of issue #15):
    /// <list type="number">
    /// <item>exclude expired and recalled batches (<see cref="IsUsable"/>) and batches with no packs;</item>
    /// <item>order by ExpiryDate ascending, then by LotNumber (deterministic tie-break);</item>
    /// <item>take from each batch in that order until the request is covered;</item>
    /// <item>if all usable batches together have less than requested → failure, NOTHING allocated (no partial
    /// dispense).</item>
    /// </list>
    /// </summary>
    /// <param name="candidates">The pharmacy's stock items of ONE medication (any order; the method sorts them).</param>
    /// <param name="requestedQuantity">Packs requested, more than 0.</param>
    /// <param name="today">Today in Sarajevo (TimeProvider.GetToday() in the handler).</param>
    /// <exception cref="ArgumentOutOfRangeException">The requested quantity is not positive (a caller bug; the
    /// validator already rejects it with a readable 400).</exception>
    public static FefoResult Allocate(IEnumerable<FefoCandidate> candidates, int requestedQuantity, DateOnly today)
    {
        if (requestedQuantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(requestedQuantity), "Tražena količina mora biti veća od 0.");

        // Steps 1 and 2: only usable batches, earliest expiry first.
        // Two batches of the same medication can expire on the same day; then the lot number decides, compared
        // ORDINALLY (character codes, "A10" < "A9"), so the result never depends on the server's culture settings.
        // Within one pharmacy and one medication the lot number is unique (Batch: unique MedicationId + LotNumber;
        // StockItem: unique PharmacyId + BatchId), so (ExpiryDate, LotNumber) already gives one fixed order. StockItemId
        // is only a last tie-breaker, so even an unusual input (e.g. two medications mixed) gets a fixed order.
        var usable = candidates
            .Where(x => x.Quantity > 0 && IsUsable(x.ExpiryDate, x.IsRecalled, today))
            .OrderBy(x => x.ExpiryDate)
            .ThenBy(x => x.LotNumber, StringComparer.Ordinal)
            .ThenBy(x => x.StockItemId)
            .ToList();

        // Step 4 first: if everything usable together is not enough, stop before allocating anything. The caller
        // rejects the whole dispense, and the message can tell how many packs ARE available.
        var available = usable.Sum(x => x.Quantity);
        if (available < requestedQuantity)
            return FefoResult.Failure(requestedQuantity, available);

        // Step 3: walk the sorted batches and take min(what the batch has, what is still missing) from each one.
        // The loop stops as soon as nothing is missing, so the later batches are not touched at all.
        var allocations = new List<FefoAllocation>();
        var remaining = requestedQuantity;

        foreach (var batch in usable)
        {
            var take = Math.Min(batch.Quantity, remaining);
            allocations.Add(new FefoAllocation(batch.StockItemId, take));
            remaining -= take;

            if (remaining == 0)
                break;
        }

        return FefoResult.Success(requestedQuantity, available, allocations);
    }
}

/// <summary>
/// Polica (#15): one batch the allocator may take packs from, i.e. one stock item of the pharmacy (one row of
/// StockItems + the expiry, lot and recall flag of its Batch). A plain value with no link to EF Core, so a unit test
/// can write <c>new FefoCandidate(1, new DateOnly(2027, 1, 15), "C2", false, 2)</c>.
/// </summary>
/// <param name="StockItemId">Id of the stock item; returned in the allocation, so the handler knows which row to decrement.</param>
/// <param name="ExpiryDate">Expiry day of the batch: the FEFO sort key.</param>
/// <param name="LotNumber">Lot number of the batch: the tie-break when two batches expire on the same day.</param>
/// <param name="IsRecalled">true = recalled batch, never allocated.</param>
/// <param name="Quantity">Packs of this batch on the pharmacy's shelf.</param>
public sealed record FefoCandidate(int StockItemId, DateOnly ExpiryDate, string LotNumber, bool IsRecalled, int Quantity);

/// <summary>
/// Polica (#15): "take <see cref="Quantity"/> packs from stock item <see cref="StockItemId"/>". One per batch used;
/// the create handler turns each one into a DispenseItem + StockMovement and decrements that stock item.
/// </summary>
public sealed record FefoAllocation(int StockItemId, int Quantity);

/// <summary>
/// Polica (#15): the answer of <see cref="FefoAllocator.Allocate"/>: either the allocations that cover the whole
/// request, or a failure with no allocations. <see cref="Available"/> is filled in both cases, so the preview can show
/// "dostupno 7" next to a line and the error message can say how many packs there are.
/// </summary>
/// <param name="IsSuccess">true = the request is fully covered by <see cref="Allocations"/>.</param>
/// <param name="RequestedQuantity">Packs that were requested.</param>
/// <param name="Available">All usable packs of the medication in the pharmacy (not expired, not recalled).</param>
/// <param name="Allocations">In FEFO order; their quantities add up to the request. Empty on failure.</param>
public sealed record FefoResult(bool IsSuccess, int RequestedQuantity, int Available, IReadOnlyList<FefoAllocation> Allocations)
{
    /// <summary>Request covered: the allocations add up to the requested quantity.</summary>
    public static FefoResult Success(int requested, int available, IReadOnlyList<FefoAllocation> allocations) =>
        new(true, requested, available, allocations);

    /// <summary>Not enough usable stock: nothing allocated (issue #15: no partial dispense).</summary>
    public static FefoResult Failure(int requested, int available) =>
        new(false, requested, available, []);
}
