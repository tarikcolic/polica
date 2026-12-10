using Market.Domain.Common;
using Market.Domain.Entities.CodeLists;
using Market.Domain.Entities.Stock;
using Market.Domain.Entities.WriteOffs;

namespace Market.Tests.WriteOffTests.UnitTests;

/// <summary>
/// Polica (#20): the rules and the status machine of a write-off (WriteOffEntity), the stock item's WriteOff and the
/// movement, tested directly on the entities: no database, no HTTP, like the transfer tests (#18, #19).
/// </summary>
/// <remarks>
/// Allowed transitions: Pending → Approved (packs leave the shelf, cost frozen) and Pending → Rejected (with a note).
/// Every other call must throw MarketDomainException (→ 409 in the API) and leave the write-off AND the stock unchanged.
/// </remarks>
public class WriteOffEntityUnitTests
{
    private static readonly DateOnly Today = new(2026, 12, 10);
    private static readonly DateTime NowUtc = new(2026, 12, 10, 9, 0, 0, DateTimeKind.Utc);

    private const int Pharmacist = 11;
    private const int Manager = 10;

    private static readonly WriteOffReasonEntity Expired = new() { Id = 1, Name = "Istekao rok trajanja", RequiresNote = false };
    private static readonly WriteOffReasonEntity Other = new() { Id = 5, Name = "Ostalo", RequiresNote = true };

    // === Propose ===

    [Fact]
    public void Propose_StartsPending_WithoutCostOrDecision_AndDoesNotChangeTheStock()
    {
        var stock = NewStock(quantity: 10, unitCost: 2.5m);

        var writeOff = WriteOffEntity.Propose(stock, Expired, 6, "  Istekla serija  ", 0, Pharmacist, NowUtc);

        Assert.Equal(WriteOffStatus.Pending, writeOff.Status);
        Assert.Equal(6, writeOff.Quantity);
        Assert.Equal("Istekla serija", writeOff.Note); // trimmed
        Assert.Equal(Pharmacist, writeOff.RequestedById);
        Assert.Null(writeOff.UnitCostSnapshot); // taken only at approval
        Assert.Null(writeOff.ApprovedAt);
        Assert.Equal(10, stock.Quantity); // a proposal only asks
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    public void Propose_QuantityNotPositive_Throws(int quantity)
    {
        Assert.Throws<MarketDomainException>(() =>
            WriteOffEntity.Propose(NewStock(10), Expired, quantity, null, 0, Pharmacist, NowUtc));
    }

    [Fact]
    public void Propose_TogetherWithPendingProposals_CannotExceedTheShelf()
    {
        // Issue #20: 10 on the shelf, another pending proposal of 6 → only 4 more can be proposed.
        var stock = NewStock(10);

        Assert.Throws<MarketDomainException>(() =>
            WriteOffEntity.Propose(stock, Expired, 5, null, pendingQuantity: 6, Pharmacist, NowUtc));

        var writeOff = WriteOffEntity.Propose(stock, Expired, 4, null, pendingQuantity: 6, Pharmacist, NowUtc);
        Assert.Equal(4, writeOff.Quantity);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Propose_ReasonRequiresNote_WithoutNote_Throws(string? note)
    {
        Assert.Throws<MarketDomainException>(() =>
            WriteOffEntity.Propose(NewStock(10), Other, 2, note, 0, Pharmacist, NowUtc));
    }

    [Fact]
    public void Propose_ReasonWithoutNoteRequirement_EmptyNoteIsStoredAsNull()
    {
        var writeOff = WriteOffEntity.Propose(NewStock(10), Expired, 2, "   ", 0, Pharmacist, NowUtc);

        Assert.Null(writeOff.Note);
    }

    [Fact]
    public void Propose_NoteTooLong_Throws()
    {
        var note = new string('x', WriteOffEntity.Constraints.NoteMaxLength + 1);

        Assert.Throws<MarketDomainException>(() =>
            WriteOffEntity.Propose(NewStock(10), Other, 2, note, 0, Pharmacist, NowUtc));
    }

    [Fact]
    public void Propose_ExpiredBatch_IsAllowed()
    {
        // Issue #20: "expired batches can be written off (the main use case)".
        var stock = NewStock(10, expiry: Today.AddDays(-3));

        var writeOff = WriteOffEntity.Propose(stock, Expired, 10, null, 0, Pharmacist, NowUtc);

        Assert.Equal(WriteOffStatus.Pending, writeOff.Status);
    }

    // === Approve ===

    [Fact]
    public void Approve_TakesThePacksOff_AndFreezesTheCostAtApproval()
    {
        var stock = NewStock(10, unitCost: 2.00m);
        var writeOff = WriteOffEntity.Propose(stock, Expired, 6, null, 0, Pharmacist, NowUtc);

        // Between the proposal and the approval a new receipt of the same lot changes the average cost:
        // (10·2.00 + 10·3.00) / 20 = 2.50. The loss is valued with THIS cost (decision of #20), not with 2.00.
        stock.Receive(10, 3.00m);

        writeOff.Approve(Manager, NowUtc.AddHours(2));

        Assert.Equal(WriteOffStatus.Approved, writeOff.Status);
        Assert.Equal(2.50m, writeOff.UnitCostSnapshot);
        Assert.Equal(14, stock.Quantity); // 20 − 6
        Assert.Equal(2.50m, stock.AverageUnitCost); // a decrement does not change the average
        Assert.Equal(Manager, writeOff.ApprovedById);
        Assert.Equal(NowUtc.AddHours(2), writeOff.ApprovedAt);
        Assert.Equal(15.00m, WriteOffEntity.Loss(writeOff.Quantity, writeOff.UnitCostSnapshot!.Value)); // 6 × 2.50
    }

    [Fact]
    public void Approve_PacksGoneSinceTheProposal_Throws_AndChangesNothing()
    {
        // Issue #20: "on approval: re-check quantity". 10 on the shelf, 8 proposed, then 5 dispensed → 5 left.
        var stock = NewStock(10);
        var writeOff = WriteOffEntity.Propose(stock, Expired, 8, null, 0, Pharmacist, NowUtc);
        stock.Dispense(5);

        var ex = Assert.Throws<MarketDomainException>(() => writeOff.Approve(Manager, NowUtc));

        Assert.Contains("5", ex.Message);
        Assert.Equal(WriteOffStatus.Pending, writeOff.Status);
        Assert.Equal(5, stock.Quantity);
        Assert.Null(writeOff.UnitCostSnapshot);
    }

    [Fact]
    public void Approve_Twice_Throws_AndTakesThePacksOnlyOnce()
    {
        var stock = NewStock(10);
        var writeOff = WriteOffEntity.Propose(stock, Expired, 4, null, 0, Pharmacist, NowUtc);
        writeOff.Approve(Manager, NowUtc);

        Assert.Throws<MarketDomainException>(() => writeOff.Approve(Manager, NowUtc));
        Assert.Equal(6, stock.Quantity);
    }

    [Fact]
    public void Approve_AfterReject_Throws()
    {
        var stock = NewStock(10);
        var writeOff = WriteOffEntity.Propose(stock, Expired, 4, null, 0, Pharmacist, NowUtc);
        writeOff.Reject(Manager, NowUtc, "Pakovanja su ispravna");

        Assert.Throws<MarketDomainException>(() => writeOff.Approve(Manager, NowUtc));
        Assert.Equal(10, stock.Quantity);
        Assert.Null(writeOff.UnitCostSnapshot);
    }

    // === Reject ===

    [Fact]
    public void Reject_StoresTheNoteAndTheDecision_StockUnchanged()
    {
        var stock = NewStock(10);
        var writeOff = WriteOffEntity.Propose(stock, Expired, 4, null, 0, Pharmacist, NowUtc);

        writeOff.Reject(Manager, NowUtc, "  Pakovanja su ispravna  ");

        Assert.Equal(WriteOffStatus.Rejected, writeOff.Status);
        Assert.Equal("Pakovanja su ispravna", writeOff.RejectionNote);
        Assert.Equal(Manager, writeOff.ApprovedById); // who decided
        Assert.Equal(10, stock.Quantity);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void Reject_WithoutNote_Throws_AndStaysPending(string? note)
    {
        var writeOff = WriteOffEntity.Propose(NewStock(10), Expired, 4, null, 0, Pharmacist, NowUtc);

        Assert.Throws<MarketDomainException>(() => writeOff.Reject(Manager, NowUtc, note));
        Assert.Equal(WriteOffStatus.Pending, writeOff.Status);
    }

    [Fact]
    public void Reject_AfterApprove_Throws()
    {
        var writeOff = WriteOffEntity.Propose(NewStock(10), Expired, 4, null, 0, Pharmacist, NowUtc);
        writeOff.Approve(Manager, NowUtc);

        Assert.Throws<MarketDomainException>(() => writeOff.Reject(Manager, NowUtc, "ipak ne"));
        Assert.Equal(WriteOffStatus.Approved, writeOff.Status);
    }

    // === Available quantity, stock item, movement ===

    [Theory]
    [InlineData(10, 0, 10)]
    [InlineData(10, 6, 4)]
    [InlineData(10, 10, 0)]
    [InlineData(3, 6, 0)] // packs were dispensed after the proposals: never negative
    public void AvailableQuantity_IsShelfMinusPending_NeverNegative(int stock, int pending, int expected)
    {
        Assert.Equal(expected, WriteOffEntity.AvailableQuantity(stock, pending));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    public void StockItemWriteOff_NotPositiveOrMoreThanTheShelf_Throws(int quantity)
    {
        var stock = NewStock(10);

        Assert.Throws<MarketDomainException>(() => stock.WriteOff(quantity));
        Assert.Equal(10, stock.Quantity);
    }

    [Fact]
    public void Movement_IsNegative_OnTheStockItem_LinkedToTheWriteOff()
    {
        var stock = NewStock(10);
        var writeOff = WriteOffEntity.Propose(stock, Expired, 4, null, 0, Pharmacist, NowUtc);
        writeOff.Approve(Manager, NowUtc);

        var movement = StockMovementEntity.ForWriteOff(writeOff, Manager, NowUtc);

        Assert.Equal(StockMovementType.WriteOff, movement.Type);
        Assert.Equal(-4, movement.QuantityChange);
        Assert.Same(stock, movement.StockItem);
        Assert.Same(writeOff, movement.WriteOff);
        Assert.Equal(Manager, movement.UserId);
    }

    // === Helpers ===

    /// <summary>A stock item of one pharmacy: one batch (lot A123) with the given packs at the given cost.</summary>
    private static StockItemEntity NewStock(int quantity, decimal unitCost = 2.5m, DateOnly? expiry = null)
    {
        var batch = BatchEntity.Create(medicationId: 1, "A123", Today.AddDays(-300), expiry ?? Today.AddDays(20));
        var stock = StockItemEntity.Create(pharmacyId: 1, batch);
        stock.Receive(quantity, unitCost);
        return stock;
    }
}
