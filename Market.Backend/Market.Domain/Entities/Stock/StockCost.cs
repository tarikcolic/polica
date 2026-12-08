namespace Market.Domain.Entities.Stock;

/// <summary>
/// Polica (#13): the purchase cost calculation of stock, as a pure function (no database, no state), so it can be unit
/// tested on its own (StockCostUnitTests) and explained on paper.
/// </summary>
public static class StockCost
{
    /// <summary>Decimal places kept for an average unit cost; the column is decimal(18,4).</summary>
    public const int AverageCostDecimals = 4;

    /// <summary>
    /// Weighted average unit cost after adding new packs to existing ones (issue #13):
    /// <c>(oldQty * oldCost + newQty * newCost) / (oldQty + newQty)</c>.
    /// </summary>
    /// <remarks>
    /// Example: 10 packs at 2.00 KM on the shelf, 30 more arrive at 3.00 KM →
    /// (10·2.00 + 30·3.00) / 40 = 110 / 40 = 2.75 KM per pack. The plain average of the two prices (2.50) would be wrong,
    /// because more packs were bought at the higher price.
    /// When the shelf is empty (oldQuantity = 0) the result is simply the new cost.
    /// Rounded to 4 decimals (AwayFromZero, the "school" rounding: 0.00005 → 0.0001), the precision of the column, so
    /// the value in memory equals the value in the database. Used when goods are received (#13) and when a transfer
    /// arrives (#19); the stored average values the stock (#21) and its losses (#20).
    /// </remarks>
    /// <param name="oldQuantity">Packs already on the shelf (0 or more).</param>
    /// <param name="oldUnitCost">Their current average cost per pack.</param>
    /// <param name="addedQuantity">Packs arriving now (more than 0).</param>
    /// <param name="addedUnitCost">Cost per pack of the arriving packs.</param>
    /// <exception cref="ArgumentOutOfRangeException">A negative old quantity or a non-positive added quantity.</exception>
    public static decimal WeightedAverage(int oldQuantity, decimal oldUnitCost, int addedQuantity, decimal addedUnitCost)
    {
        if (oldQuantity < 0)
            throw new ArgumentOutOfRangeException(nameof(oldQuantity), "Stanje ne može biti negativno.");

        if (addedQuantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(addedQuantity), "Dodana količina mora biti veća od 0.");

        // int * decimal is decimal: no floating point error (0.1 + 0.2 is exactly 0.3 in decimal, not in double).
        var totalCost = oldQuantity * oldUnitCost + addedQuantity * addedUnitCost;
        var totalQuantity = oldQuantity + addedQuantity;

        return Math.Round(totalCost / totalQuantity, AverageCostDecimals, MidpointRounding.AwayFromZero);
    }
}
