using Market.Domain.Common;
using Market.Domain.Entities.Stock;

namespace Market.Tests.StockTests.UnitTests;

/// <summary>
/// Polica (#13): the weighted average purchase cost (StockCost.WeightedAverage) and its use by StockItemEntity.Receive,
/// tested directly in the Domain: no database, no HTTP. Acceptance criterion of #13: "unit test: weighted average (at
/// least two cases)".
/// </summary>
public class StockCostUnitTests
{
    [Theory]
    // empty shelf: the average is simply the new cost
    [InlineData(0, 0.0, 20, 2.40, 2.40)]
    // 10 packs at 2.00 + 30 at 3.00 = 110 / 40 = 2.75 (not the plain average 2.50: more packs were bought at 3.00)
    [InlineData(10, 2.00, 30, 3.00, 2.75)]
    // same price on both sides: the average does not move
    [InlineData(15, 1.80, 5, 1.80, 1.80)]
    // 3 at 1.00 + 4 at 2.00 = 11 / 7 = 1.571428... → rounded to 4 decimals (the column's precision)
    [InlineData(3, 1.00, 4, 2.00, 1.5714)]
    public void WeightedAverage_ReturnsCostWeightedByQuantity(
        int oldQuantity, double oldCost, int addedQuantity, double addedCost, double expected)
    {
        // InlineData cannot hold decimal constants, so the values come in as double and are converted here.
        var result = StockCost.WeightedAverage(oldQuantity, (decimal)oldCost, addedQuantity, (decimal)addedCost);

        Assert.Equal((decimal)expected, result);
    }

    [Fact]
    public void WeightedAverage_AddingNothing_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => StockCost.WeightedAverage(10, 2m, 0, 3m));
    }

    [Fact]
    public void StockItemReceive_TwiceAtDifferentPrices_RaisesQuantityAndRecomputesAverage()
    {
        // Issue #13: a second receipt of the same lot increases the SAME stock item and recomputes the average.
        var batch = BatchEntity.Create(medicationId: 1, "a123 ", new DateOnly(2026, 1, 1), new DateOnly(2028, 1, 1));
        var stock = StockItemEntity.Create(pharmacyId: 1, batch);

        stock.Receive(4, 2.00m);
        Assert.Equal(4, stock.Quantity);
        Assert.Equal(2.00m, stock.AverageUnitCost);

        stock.Receive(6, 3.00m); // (4·2 + 6·3) / 10 = 26 / 10 = 2.6
        Assert.Equal(10, stock.Quantity);
        Assert.Equal(2.6m, stock.AverageUnitCost);
    }

    [Fact]
    public void StockItemReceive_NonPositiveQuantityOrCost_Throws()
    {
        var batch = BatchEntity.Create(1, "L1", new DateOnly(2026, 1, 1), new DateOnly(2028, 1, 1));
        var stock = StockItemEntity.Create(1, batch);

        Assert.Throws<MarketDomainException>(() => stock.Receive(0, 2m));
        Assert.Throws<MarketDomainException>(() => stock.Receive(5, 0m));
        Assert.Equal(0, stock.Quantity); // unchanged
    }

    [Fact]
    public void BatchCreate_NormalizesLotNumber_AndRejectsExpiryNotAfterManufacture()
    {
        var batch = BatchEntity.Create(1, "  a123 ", new DateOnly(2026, 1, 1), new DateOnly(2028, 1, 1));
        Assert.Equal("A123", batch.LotNumber); // trimmed and uppercase, so "a123" finds the stored lot

        // Issue #13: ExpiryDate > ManufactureDate (the same day is not enough).
        Assert.Throws<MarketDomainException>(() =>
            BatchEntity.Create(1, "B1", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1)));
    }
}
