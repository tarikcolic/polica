using Market.Domain.Common;
using Market.Domain.Entities.Stock;
using Market.Domain.Entities.Transfers;

namespace Market.Tests.TransferTests.UnitTests;

/// <summary>
/// Polica (#19): shipping and receipt of a transfer (StockTransferEntity.Ship / Receive), the stock item's TransferOut and
/// the two transfer movements, tested directly on the entities: no database, no HTTP, like the #18 status tests.
/// </summary>
/// <remarks>
/// Allowed transitions of #19: Approved → Shipped (packs leave the source), Shipped → Received (packs arrive in the
/// destination). Every other call must throw MarketDomainException (→ 409 in the API) and leave the transfer AND the
/// stock unchanged. Dates are fixed values, so the tests do not depend on the day they run. (A recalled batch cannot be
/// built here, see StockTransferStatusUnitTests; the rule is the same check that Request and Approve use.)
/// </remarks>
public class StockTransferShipReceiveUnitTests
{
    private static readonly DateOnly Today = new(2026, 12, 10);
    private static readonly DateTime NowUtc = new(2026, 12, 10, 9, 0, 0, DateTimeKind.Utc);

    private const int SourcePharmacy = 1;
    private const int DestinationPharmacy = 3;
    private const int SourceManager = 10;
    private const int DestinationManager = 30;
    private const int SourcePharmacist = 11;
    private const int DestinationPharmacist = 31;

    // === Ship ===

    [Fact]
    public void Ship_FromApproved_TakesThePacksOffTheSource_AndFreezesTheCost()
    {
        var transfer = NewApproved(stockQuantity: 40, transferQuantity: 12, unitCost: 2.5m);

        transfer.Ship(SourcePharmacist, NowUtc, Today);

        Assert.Equal(StockTransferStatus.Shipped, transfer.Status);
        Assert.Equal(28, transfer.FromStockItem.Quantity); // 40 − 12, at once (design decision of #19)
        Assert.Equal(2.5m, transfer.FromStockItem.AverageUnitCost); // a decrement does not change the average
        Assert.Equal(2.5m, transfer.UnitCostSnapshot); // the source's average on the day of shipping
        Assert.Equal(SourcePharmacist, transfer.ShippedById);
        Assert.Equal(NowUtc, transfer.ShippedAt);
        Assert.Null(transfer.ReceivedAt);
    }

    [Fact]
    public void Ship_WhileStillRequested_Throws_AndChangesNothing()
    {
        var stock = NewStock(quantity: 40, unitCost: 2.5m);
        var transfer = StockTransferEntity.Request(stock, DestinationPharmacy, 12, "razlog", 0, SourceManager, NowUtc, Today);

        Assert.Throws<MarketDomainException>(() => transfer.Ship(SourcePharmacist, NowUtc, Today));

        Assert.Equal(StockTransferStatus.Requested, transfer.Status);
        Assert.Equal(40, stock.Quantity);
        Assert.Null(transfer.UnitCostSnapshot);
    }

    [Fact]
    public void Ship_Twice_Throws_AndTakesThePacksOnlyOnce()
    {
        var transfer = NewApproved(stockQuantity: 40, transferQuantity: 12);
        transfer.Ship(SourcePharmacist, NowUtc, Today);

        Assert.Throws<MarketDomainException>(() => transfer.Ship(SourcePharmacist, NowUtc, Today));
        Assert.Equal(28, transfer.FromStockItem.Quantity);
    }

    [Fact]
    public void Ship_AfterCancel_Throws()
    {
        var transfer = NewApproved(stockQuantity: 40, transferQuantity: 12);
        transfer.Cancel();

        Assert.Throws<MarketDomainException>(() => transfer.Ship(SourcePharmacist, NowUtc, Today));
        Assert.Equal(40, transfer.FromStockItem.Quantity);
    }

    [Fact]
    public void Ship_PacksDispensedAfterTheApproval_Throws_AndChangesNothing()
    {
        // Issue #19: "quantity still available". 40 on the shelf, 30 approved for the transfer, then a pharmacist
        // dispenses 15 of them → only 25 left, the transfer cannot leave with 30.
        var transfer = NewApproved(stockQuantity: 40, transferQuantity: 30);
        transfer.FromStockItem.Dispense(15);

        var ex = Assert.Throws<MarketDomainException>(() => transfer.Ship(SourcePharmacist, NowUtc, Today));

        Assert.Contains("25", ex.Message); // tells the user how many packs are left
        Assert.Equal(StockTransferStatus.Approved, transfer.Status);
        Assert.Equal(25, transfer.FromStockItem.Quantity);
        Assert.Null(transfer.UnitCostSnapshot);
        Assert.Null(transfer.ShippedAt);
    }

    [Fact]
    public void Ship_ExactlyWhatIsOnTheShelf_EmptiesTheStockItem()
    {
        var transfer = NewApproved(stockQuantity: 40, transferQuantity: 30);
        transfer.FromStockItem.Dispense(10); // 30 left, exactly the transfer

        transfer.Ship(SourcePharmacist, NowUtc, Today);

        Assert.Equal(0, transfer.FromStockItem.Quantity);
        Assert.Equal(StockTransferStatus.Shipped, transfer.Status);
    }

    [Fact]
    public void Ship_BatchExpiredSinceTheApproval_Throws()
    {
        // Approved on 10.12. for a batch that expires on 12.12.; nobody ships it before 12.12. (expiry day = expired).
        var transfer = NewApproved(stockQuantity: 40, transferQuantity: 12, expiry: Today.AddDays(2));

        Assert.Throws<MarketDomainException>(() => transfer.Ship(SourcePharmacist, NowUtc.AddDays(2), Today.AddDays(2)));
        Assert.Equal(StockTransferStatus.Approved, transfer.Status);
        Assert.Equal(40, transfer.FromStockItem.Quantity);
    }

    [Fact]
    public void Cancel_AfterShip_Throws()
    {
        // The packs are on the road: the transfer can no longer "not happen".
        var transfer = NewApproved(stockQuantity: 40, transferQuantity: 12);
        transfer.Ship(SourcePharmacist, NowUtc, Today);

        Assert.Throws<MarketDomainException>(transfer.Cancel);
        Assert.Equal(StockTransferStatus.Shipped, transfer.Status);
    }

    // === Receive ===

    [Fact]
    public void Receive_IntoANewStockItem_TakesTheSnapshotCost_AndTheSameBatch()
    {
        var transfer = NewShipped(stockQuantity: 40, transferQuantity: 12, unitCost: 2.5m);

        // What the handler does when the destination has no packs of this lot yet: a new, empty stock item of the SAME
        // Batch object (acceptance criterion: the batch keeps its lot and expiry across pharmacies).
        var destination = StockItemEntity.Create(DestinationPharmacy, transfer.FromStockItem.Batch);

        transfer.Receive(destination, DestinationPharmacist, NowUtc.AddHours(3));

        Assert.Equal(StockTransferStatus.Received, transfer.Status);
        Assert.Equal(12, destination.Quantity);
        Assert.Equal(2.5m, destination.AverageUnitCost); // empty shelf → the average is simply the snapshot
        Assert.Same(transfer.FromStockItem.Batch, destination.Batch);
        Assert.Equal(28, transfer.FromStockItem.Quantity); // the source is not touched again
        Assert.Equal(DestinationPharmacist, transfer.ReceivedById);
        Assert.Equal(NowUtc.AddHours(3), transfer.ReceivedAt);
    }

    [Fact]
    public void Receive_IntoExistingStock_RecomputesTheWeightedAverage()
    {
        // The destination already has 10 packs of this lot at 2.00 KM; 30 arrive at the source's 3.00 KM.
        // (10·2.00 + 30·3.00) / 40 = 110 / 40 = 2.75 KM: the #13 method, StockCost.WeightedAverage.
        var transfer = NewShipped(stockQuantity: 40, transferQuantity: 30, unitCost: 3.00m);
        var destination = StockItemEntity.Create(DestinationPharmacy, transfer.FromStockItem.Batch);
        destination.Receive(10, 2.00m);

        transfer.Receive(destination, DestinationPharmacist, NowUtc);

        Assert.Equal(40, destination.Quantity);
        Assert.Equal(2.75m, destination.AverageUnitCost);
    }

    [Fact]
    public void Receive_BeforeShipping_Throws_AndChangesNothing()
    {
        var transfer = NewApproved(stockQuantity: 40, transferQuantity: 12);
        var destination = StockItemEntity.Create(DestinationPharmacy, transfer.FromStockItem.Batch);

        Assert.Throws<MarketDomainException>(() => transfer.Receive(destination, DestinationPharmacist, NowUtc));

        Assert.Equal(StockTransferStatus.Approved, transfer.Status);
        Assert.Equal(0, destination.Quantity);
        Assert.Equal(40, transfer.FromStockItem.Quantity);
    }

    [Fact]
    public void Receive_Twice_Throws_AndAddsThePacksOnlyOnce()
    {
        var transfer = NewShipped(stockQuantity: 40, transferQuantity: 12);
        var destination = StockItemEntity.Create(DestinationPharmacy, transfer.FromStockItem.Batch);
        transfer.Receive(destination, DestinationPharmacist, NowUtc);

        Assert.Throws<MarketDomainException>(() => transfer.Receive(destination, DestinationPharmacist, NowUtc));
        Assert.Equal(12, destination.Quantity);
    }

    [Fact]
    public void Receive_IntoAStockItemOfAnotherPharmacy_Throws()
    {
        var transfer = NewShipped(stockQuantity: 40, transferQuantity: 12);
        var wrongPharmacy = StockItemEntity.Create(pharmacyId: 99, transfer.FromStockItem.Batch);

        Assert.Throws<MarketDomainException>(() => transfer.Receive(wrongPharmacy, DestinationPharmacist, NowUtc));
        Assert.Equal(StockTransferStatus.Shipped, transfer.Status);
        Assert.Equal(0, wrongPharmacy.Quantity);
    }

    // === Stock item and movements ===

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    [InlineData(41)]
    public void TransferOut_NotPositiveOrMoreThanTheShelf_Throws(int quantity)
    {
        var stock = NewStock(quantity: 40, unitCost: 2.5m);

        Assert.Throws<MarketDomainException>(() => stock.TransferOut(quantity));
        Assert.Equal(40, stock.Quantity);
    }

    [Fact]
    public void Movements_OutIsNegativeOnTheSource_InIsPositiveOnTheDestination_BothLinkedToTheTransfer()
    {
        var transfer = NewShipped(stockQuantity: 40, transferQuantity: 12);
        var destination = StockItemEntity.Create(DestinationPharmacy, transfer.FromStockItem.Batch);
        transfer.Receive(destination, DestinationPharmacist, NowUtc);

        var outMovement = StockMovementEntity.ForTransferOut(transfer, SourcePharmacist, NowUtc);
        var inMovement = StockMovementEntity.ForTransferIn(destination, transfer, DestinationPharmacist, NowUtc);

        Assert.Equal(StockMovementType.TransferOut, outMovement.Type);
        Assert.Equal(-12, outMovement.QuantityChange);
        Assert.Same(transfer.FromStockItem, outMovement.StockItem);
        Assert.Same(transfer, outMovement.StockTransfer);

        Assert.Equal(StockMovementType.TransferIn, inMovement.Type);
        Assert.Equal(12, inMovement.QuantityChange);
        Assert.Same(destination, inMovement.StockItem);
        Assert.Same(transfer, inMovement.StockTransfer);

        // The two movements cancel out: the chain as a whole has exactly as many packs as before.
        Assert.Equal(0, outMovement.QuantityChange + inMovement.QuantityChange);
    }

    // === Helpers ===

    /// <summary>A stock item of the source pharmacy: one batch (lot A123) with the given packs at the given cost.</summary>
    private static StockItemEntity NewStock(int quantity, decimal unitCost, DateOnly? expiry = null)
    {
        var batch = BatchEntity.Create(medicationId: 1, "A123", Today.AddDays(-300), expiry ?? Today.AddDays(25));
        var stock = StockItemEntity.Create(SourcePharmacy, batch);
        stock.Receive(quantity, unitCost);
        return stock;
    }

    /// <summary>A transfer requested by the source manager and approved by the destination manager.</summary>
    private static StockTransferEntity NewApproved(
        int stockQuantity, int transferQuantity, decimal unitCost = 2.5m, DateOnly? expiry = null)
    {
        var transfer = StockTransferEntity.Request(
            NewStock(stockQuantity, unitCost, expiry), DestinationPharmacy, transferQuantity, "Rok ističe",
            openTransferQuantity: 0, SourceManager, NowUtc, Today);
        transfer.Approve(DestinationManager, NowUtc, Today);
        return transfer;
    }

    /// <summary>An approved transfer that the source pharmacist has shipped today.</summary>
    private static StockTransferEntity NewShipped(int stockQuantity, int transferQuantity, decimal unitCost = 2.5m)
    {
        var transfer = NewApproved(stockQuantity, transferQuantity, unitCost);
        transfer.Ship(SourcePharmacist, NowUtc, Today);
        return transfer;
    }
}
