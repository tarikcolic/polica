namespace Market.Domain.Entities.Stock;

/// <summary>
/// Polica (#17): the rules of the transfer destination suggestion (prijedlog odredišta za transfer), as pure functions
/// (no database, no clock, no state), so the unit tests (TransferSuggestionRulesUnitTests) can check them with fixed
/// numbers.
/// </summary>
/// <remarks>
/// Step 5 of the main flow (#3): a batch is close to expiry in pharmacy A; the manager asks "which other pharmacy sells
/// this medication fast enough to use it up before it expires?". GetTransferSuggestionsQueryHandler (Application) adds
/// up, in ONE SQL query, how many packs every other active pharmacy dispensed in the last N days (the consumption) and
/// how many usable packs it holds now; this class then turns the consumption into an estimate for each of those rows.
/// </remarks>
public static class TransferSuggestionRules
{
    /// <summary>
    /// How many pharmacies the suggestion lists at most (issue #17: "sort by consumption descending, top 5"). The SQL
    /// query takes only this many rows (TOP 5), so the estimate below runs for at most five rows.
    /// </summary>
    public const int MaxSuggestions = 5;

    /// <summary>
    /// The packs a destination pharmacy can be expected to sell before the batch expires (issue #17):
    /// <code>
    /// consumption / lookbackDays * daysUntilExpiry
    /// </code>
    /// i.e. its average daily sales of this medication over the last <paramref name="lookbackDays"/> days, times the
    /// days the batch still has. Example: 12 packs in 30 days = 0.4 per day; with 45 days left → 18 packs.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>Rounded DOWN to whole packs: stock is counted in packs (no partial packs), and "4.67 packs" can only mean
    /// that 4 are sold for sure. Rounding down keeps the estimate on the safe side.</item>
    /// <item>The multiplication comes first, in integers (<c>consumption * days / lookbackDays</c>): dividing first would
    /// throw away the fraction too early (12 / 30 = 0 in integer division). For non-negative numbers integer division is
    /// exactly "rounding down". The product is a <c>long</c>, so a large consumption times many days cannot overflow
    /// an <c>int</c>.</item>
    /// <item>An expired batch (0 days left or fewer, the same rule as the red "Istekla" badge, ExpiryAlertRules) can no
    /// longer be sold anywhere: the estimate is 0. A transfer of an expired batch is refused anyway (#18).</item>
    /// </list>
    /// </remarks>
    /// <param name="consumption">Packs the pharmacy dispensed in the look-back period (from the SQL query; 0 or more).</param>
    /// <param name="lookbackDays">TransferSuggestionLookbackDays from Settings (#11); always more than 0 there.</param>
    /// <param name="daysUntilExpiry">ExpiryAlertRules.DaysLeft of the batch (0 = expires today, negative = expired).</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A negative consumption or a look-back period that is not positive: a wrong call, not a user error (Settings
    /// already validates the period), so it fails loudly instead of quietly dividing by zero.
    /// </exception>
    public static int EstimatedSellThrough(int consumption, int lookbackDays, int daysUntilExpiry)
    {
        if (consumption < 0)
            throw new ArgumentOutOfRangeException(nameof(consumption), "Potrošnja ne može biti negativna.");

        if (lookbackDays <= 0)
            throw new ArgumentOutOfRangeException(nameof(lookbackDays), "Period potrošnje mora biti veći od 0 dana.");

        if (daysUntilExpiry <= 0)
            return 0;

        var estimate = (long)consumption * daysUntilExpiry / lookbackDays;

        // Can only exceed int.MaxValue with absurd inputs (billions of packs); capped so the result always fits.
        return estimate > int.MaxValue ? int.MaxValue : (int)estimate;
    }
}
