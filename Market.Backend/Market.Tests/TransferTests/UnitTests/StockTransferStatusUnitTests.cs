using Market.Domain.Common;
using Market.Domain.Entities.Stock;
using Market.Domain.Entities.Transfers;

namespace Market.Tests.TransferTests.UnitTests;

/// <summary>
/// Polica (#18): the status machine and the request rules of a transfer (StockTransferEntity), tested directly on the
/// entity: no database, no HTTP, no DI, like the purchase order status tests of #12.
/// </summary>
/// <remarks>
/// Allowed transitions of #18: Requested → Approved, Requested → Rejected (with a note), Requested / Approved → Cancelled.
/// Every other call must throw MarketDomainException (→ 409 in the API) and leave the transfer unchanged.
/// Dates are fixed values, so the tests do not depend on the day they run. (A recalled batch cannot be built here: no
/// code path recalls a batch yet, IsRecalled has a private setter. The rule is the same one-line check as "expired".)
/// </remarks>
public class StockTransferStatusUnitTests
{
    private static readonly DateOnly Today = new(2026, 12, 9);
    private static readonly DateTime NowUtc = new(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);

    private const int SourcePharmacy = 1;
    private const int DestinationPharmacy = 3;
    private const int SourceManager = 10;
    private const int DestinationManager = 30;

    // === Request ===

    [Fact]
    public void Request_StartsAsRequested_WithNoDecision()
    {
        var transfer = NewRequest(quantity: 12, reason: "  Rok ističe, AP-03 brže prodaje  ");

        Assert.Equal(StockTransferStatus.Requested, transfer.Status);
        Assert.Equal(12, transfer.Quantity);
        Assert.Equal(DestinationPharmacy, transfer.ToPharmacyId);
        Assert.Equal("Rok ističe, AP-03 brže prodaje", transfer.Reason); // trimmed
        Assert.Equal(SourceManager, transfer.RequestedById);
        Assert.Equal(NowUtc, transfer.RequestedAt);
        Assert.Null(transfer.ApprovedAt);
        Assert.Null(transfer.ApprovedById);
        Assert.Null(transfer.UnitCostSnapshot); // taken at Ship (#19)
    }

    [Fact]
    public void Request_DoesNotChangeTheStockItem()
    {
        var stock = NewStock(quantity: 40, expiry: Today.AddDays(25));
        var averageBefore = stock.AverageUnitCost;

        StockTransferEntity.Request(stock, DestinationPharmacy, 30, "razlog", 0, SourceManager, NowUtc, Today);

        // Acceptance criterion of #18: stock quantities do NOT change (they move at Ship / Receive in #19).
        Assert.Equal(40, stock.Quantity);
        Assert.Equal(averageBefore, stock.AverageUnitCost);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Request_QuantityNotPositive_Throws(int quantity)
    {
        Assert.Throws<MarketDomainException>(() => NewRequest(quantity: quantity));
    }

    [Fact]
    public void Request_MoreThanAvailable_Throws_ExactlyAvailable_IsAllowed()
    {
        // 40 on the shelf, 30 already promised to another open transfer → 10 available.
        var stock = NewStock(quantity: 40, expiry: Today.AddDays(25));

        Assert.Throws<MarketDomainException>(() =>
            StockTransferEntity.Request(stock, DestinationPharmacy, 11, "razlog", 30, SourceManager, NowUtc, Today));

        var transfer = StockTransferEntity.Request(stock, DestinationPharmacy, 10, "razlog", 30, SourceManager, NowUtc, Today);
        Assert.Equal(10, transfer.Quantity);
    }

    [Fact]
    public void Request_BatchExpiringToday_Throws_ExpiringTomorrow_IsAllowed()
    {
        // The project-wide rule (#15): a batch whose expiry day is today is already expired.
        Assert.Throws<MarketDomainException>(() => NewRequest(expiry: Today));
        Assert.Throws<MarketDomainException>(() => NewRequest(expiry: Today.AddDays(-3)));

        Assert.Equal(StockTransferStatus.Requested, NewRequest(expiry: Today.AddDays(1)).Status);
    }

    [Fact]
    public void Request_DestinationIsTheSource_Throws()
    {
        var stock = NewStock(quantity: 40, expiry: Today.AddDays(25));

        Assert.Throws<MarketDomainException>(() =>
            StockTransferEntity.Request(stock, SourcePharmacy, 5, "razlog", 0, SourceManager, NowUtc, Today));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Request_WithoutReason_Throws(string reason)
    {
        Assert.Throws<MarketDomainException>(() => NewRequest(reason: reason));
    }

    [Fact]
    public void Request_ReasonTooLong_Throws()
    {
        var reason = new string('x', StockTransferEntity.Constraints.ReasonMaxLength + 1);
        Assert.Throws<MarketDomainException>(() => NewRequest(reason: reason));
    }

    // === Allowed transitions ===

    [Fact]
    public void Approve_FromRequested_RecordsTheDecision()
    {
        var transfer = NewRequest();
        var decidedAt = NowUtc.AddHours(2);

        transfer.Approve(DestinationManager, decidedAt, Today);

        Assert.Equal(StockTransferStatus.Approved, transfer.Status);
        Assert.Equal(DestinationManager, transfer.ApprovedById);
        Assert.Equal(decidedAt, transfer.ApprovedAt);
        Assert.Null(transfer.RejectionNote);
    }

    [Fact]
    public void Reject_FromRequested_StoresTheNoteAndTheDecision()
    {
        var transfer = NewRequest();

        transfer.Reject(DestinationManager, NowUtc, "  Imamo dovoljno zalihe  ");

        Assert.Equal(StockTransferStatus.Rejected, transfer.Status);
        Assert.Equal("Imamo dovoljno zalihe", transfer.RejectionNote);
        // The decision columns hold "who decided and when" for a rejection too (decision for #18).
        Assert.Equal(DestinationManager, transfer.ApprovedById);
        Assert.Equal(NowUtc, transfer.ApprovedAt);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Reject_WithoutNote_Throws_AndStaysRequested(string note)
    {
        var transfer = NewRequest();

        // Issue #18: rejection note required on reject.
        Assert.Throws<MarketDomainException>(() => transfer.Reject(DestinationManager, NowUtc, note));

        Assert.Equal(StockTransferStatus.Requested, transfer.Status);
        Assert.Null(transfer.ApprovedById);
    }

    [Fact]
    public void Cancel_FromRequested_And_FromApproved()
    {
        var requested = NewRequest();
        requested.Cancel();
        Assert.Equal(StockTransferStatus.Cancelled, requested.Status);

        var approved = NewRequest();
        approved.Approve(DestinationManager, NowUtc, Today);
        approved.Cancel();
        Assert.Equal(StockTransferStatus.Cancelled, approved.Status);
    }

    // === Invalid transitions: throw and change nothing ===

    [Fact]
    public void Approve_Twice_Throws()
    {
        var transfer = NewRequest();
        transfer.Approve(DestinationManager, NowUtc, Today);

        Assert.Throws<MarketDomainException>(() => transfer.Approve(DestinationManager, NowUtc.AddHours(1), Today));
        Assert.Equal(NowUtc, transfer.ApprovedAt); // the first decision stays
    }

    [Fact]
    public void Reject_AfterApprove_Throws()
    {
        var transfer = NewRequest();
        transfer.Approve(DestinationManager, NowUtc, Today);

        Assert.Throws<MarketDomainException>(() => transfer.Reject(DestinationManager, NowUtc, "ipak ne"));
        Assert.Equal(StockTransferStatus.Approved, transfer.Status);
        Assert.Null(transfer.RejectionNote);
    }

    [Fact]
    public void Approve_AfterReject_Throws()
    {
        var transfer = NewRequest();
        transfer.Reject(DestinationManager, NowUtc, "ne treba nam");

        Assert.Throws<MarketDomainException>(() => transfer.Approve(DestinationManager, NowUtc, Today));
        Assert.Equal(StockTransferStatus.Rejected, transfer.Status);
    }

    [Fact]
    public void Cancel_AfterReject_Throws()
    {
        var transfer = NewRequest();
        transfer.Reject(DestinationManager, NowUtc, "ne treba nam");

        Assert.Throws<MarketDomainException>(() => transfer.Cancel());
        Assert.Equal(StockTransferStatus.Rejected, transfer.Status);
    }

    [Fact]
    public void AnyChange_AfterCancel_Throws()
    {
        var transfer = NewRequest();
        transfer.Cancel();

        Assert.Throws<MarketDomainException>(() => transfer.Cancel());
        Assert.Throws<MarketDomainException>(() => transfer.Approve(DestinationManager, NowUtc, Today));
        Assert.Throws<MarketDomainException>(() => transfer.Reject(DestinationManager, NowUtc, "kasno"));
        Assert.Equal(StockTransferStatus.Cancelled, transfer.Status);
        Assert.Null(transfer.ApprovedById);
    }

    [Fact]
    public void Approve_BatchExpiredSinceTheRequest_Throws()
    {
        // Requested on 09.12. for a batch that expires on 11.12.; the destination looks at it only on 11.12.
        var transfer = NewRequest(expiry: Today.AddDays(2));

        Assert.Throws<MarketDomainException>(() => transfer.Approve(DestinationManager, NowUtc.AddDays(2), Today.AddDays(2)));
        Assert.Equal(StockTransferStatus.Requested, transfer.Status);
    }

    // === Available quantity ===

    [Theory]
    [InlineData(40, 0, 40)]
    [InlineData(40, 30, 10)]
    [InlineData(40, 40, 0)]
    [InlineData(10, 25, 0)] // packs were dispensed after the requests: never negative
    public void AvailableQuantity_IsStockMinusOpenTransfers_NeverNegative(int stock, int open, int expected)
    {
        Assert.Equal(expected, StockTransferEntity.AvailableQuantity(stock, open));
    }

    // === Helpers ===

    /// <summary>A stock item of the source pharmacy: one batch with the given expiry and packs.</summary>
    private static StockItemEntity NewStock(int quantity, DateOnly expiry)
    {
        var batch = BatchEntity.Create(medicationId: 1, "A123", Today.AddDays(-300), expiry);
        var stock = StockItemEntity.Create(SourcePharmacy, batch);
        stock.Receive(quantity, 2.5m);
        return stock;
    }

    /// <summary>A Requested transfer from a 40-pack stock item to the destination pharmacy.</summary>
    private static StockTransferEntity NewRequest(int quantity = 5, string reason = "Rok ističe", DateOnly? expiry = null) =>
        StockTransferEntity.Request(
            NewStock(quantity: 40, expiry: expiry ?? Today.AddDays(25)),
            DestinationPharmacy,
            quantity,
            reason,
            openTransferQuantity: 0,
            SourceManager,
            NowUtc,
            Today);
}
