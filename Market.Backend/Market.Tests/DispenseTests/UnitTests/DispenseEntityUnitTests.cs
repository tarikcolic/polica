using Market.Domain.Common;
using Market.Domain.Entities.Dispensing;
using Market.Domain.Entities.Stock;

namespace Market.Tests.DispenseTests.UnitTests;

/// <summary>
/// Polica (#15): the Domain rules of a dispense that do not need the database: the prescription number rule
/// (DispenseEntity.Create), and what AddItem does to the stock item (decrement, cost snapshot, never below zero).
/// </summary>
public class DispenseEntityUnitTests
{
    private static readonly DateTime Now = new(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Create_Prescription_RequiresPrescriptionNumber_OverTheCounterStoresNone()
    {
        // Issue #15: "Type Prescription → PrescriptionNumber required" (whitespace counts as missing).
        Assert.Throws<MarketDomainException>(() =>
            DispenseEntity.Create("DSP-2026-00001", DispenseType.Prescription, "   ", 1, 1, Now));

        var prescription = DispenseEntity.Create("DSP-2026-00002", DispenseType.Prescription, " RP-1 ", 1, 1, Now);
        Assert.Equal("RP-1", prescription.PrescriptionNumber); // trimmed

        // Over the counter: a number sent by mistake is not stored.
        var otc = DispenseEntity.Create("DSP-2026-00003", DispenseType.OverTheCounter, "RP-2", 1, 1, Now);
        Assert.Null(otc.PrescriptionNumber);
    }

    [Fact]
    public void AddItem_DecrementsStock_AndSnapshotsAverageCost()
    {
        var stock = StockWith(pharmacyId: 1, quantity: 10, unitCost: 2.45m);
        var dispense = DispenseEntity.Create("DSP-2026-00004", DispenseType.OverTheCounter, null, 1, 1, Now);

        var item = dispense.AddItem(stock, 4);

        Assert.Equal(6, stock.Quantity); // 10 - 4
        Assert.Equal(2.45m, stock.AverageUnitCost); // dispensing does not change the average
        Assert.Equal(4, item.Quantity);
        Assert.Equal(2.45m, item.UnitCostSnapshot); // the cost of these packs at the moment they left
        Assert.Same(item, Assert.Single(dispense.Items));
    }

    [Fact]
    public void AddItem_MoreThanOnShelf_Throws_AndChangesNothing()
    {
        var stock = StockWith(pharmacyId: 1, quantity: 3, unitCost: 1m);
        var dispense = DispenseEntity.Create("DSP-2026-00005", DispenseType.OverTheCounter, null, 1, 1, Now);

        // The entity's own guard against negative stock (the database adds RowVersion and CHECK Quantity >= 0).
        Assert.Throws<MarketDomainException>(() => dispense.AddItem(stock, 4));

        Assert.Equal(3, stock.Quantity);
        Assert.Empty(dispense.Items);
    }

    [Fact]
    public void AddItem_StockOfAnotherPharmacy_Throws()
    {
        var otherPharmacysStock = StockWith(pharmacyId: 2, quantity: 5, unitCost: 1m);
        var dispense = DispenseEntity.Create("DSP-2026-00006", DispenseType.OverTheCounter, null, 1, 1, Now);

        Assert.Throws<MarketDomainException>(() => dispense.AddItem(otherPharmacysStock, 1));
        Assert.Equal(5, otherPharmacysStock.Quantity);
    }

    [Fact]
    public void FormatNumber_PadsToFiveDigits()
    {
        Assert.Equal("DSP-2026-00017", DispenseEntity.FormatNumber(2026, 17));
    }

    /// <summary>A stock item with <paramref name="quantity"/> packs, built with the same methods as a goods receipt.</summary>
    private static StockItemEntity StockWith(int pharmacyId, int quantity, decimal unitCost)
    {
        var batch = BatchEntity.Create(1, "L1", new DateOnly(2026, 1, 1), new DateOnly(2028, 1, 1));
        var stock = StockItemEntity.Create(pharmacyId, batch);
        stock.Receive(quantity, unitCost);
        return stock;
    }
}
