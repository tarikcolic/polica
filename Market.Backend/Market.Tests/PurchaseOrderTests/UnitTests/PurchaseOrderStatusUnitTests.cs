using Market.Domain.Common;
using Market.Domain.Entities.PurchaseOrders;

namespace Market.Tests.PurchaseOrderTests.UnitTests;

/// <summary>
/// Polica (#12): the status machine of a purchase order (PurchaseOrderEntity), tested directly on the entity:
/// no database, no HTTP, no DI. That is possible because the transitions are plain methods of the Domain class.
/// </summary>
/// <remarks>
/// Issue #12, optional unit test: "invalid status transitions throw". Allowed transitions:
/// Draft → Sent → PartiallyReceived → Received, Draft → Cancelled, Sent → Cancelled (nothing received yet).
/// Every other call must throw MarketDomainException (→ 409 in the API) and leave the order unchanged.
/// Dates are fixed values, so the tests do not depend on the day they run.
/// </remarks>
public class PurchaseOrderStatusUnitTests
{
    private static readonly DateOnly Today = new(2026, 12, 7);
    private static readonly DateTime NowUtc = new(2026, 12, 7, 9, 30, 0, DateTimeKind.Utc);

    private const int Paracetamol = 1;
    private const int Ibuprofen = 2;
    private const int Amoxicillin = 3;

    // === Creating and editing a draft ===

    [Fact]
    public void CreateDraft_StartsAsDraftWithLinesAndNothingReceived()
    {
        var order = NewDraft();

        Assert.Equal(PurchaseOrderStatus.Draft, order.Status);
        Assert.Null(order.OrderedAt); // set only by Send
        Assert.Equal(2, order.Items.Count);
        Assert.All(order.Items, item => Assert.Equal(0, item.ReceivedQuantity));
    }

    [Fact]
    public void CreateDraft_WithoutLines_Throws()
    {
        Assert.Throws<MarketDomainException>(() => PurchaseOrderEntity.CreateDraft(
            "PO-2026-00001", pharmacyId: 1, createdById: 1, supplierId: 1, Today.AddDays(3), note: null,
            lines: []));
    }

    [Fact]
    public void CreateDraft_SameMedicationTwice_Throws()
    {
        Assert.Throws<MarketDomainException>(() => PurchaseOrderEntity.CreateDraft(
            "PO-2026-00001", pharmacyId: 1, createdById: 1, supplierId: 1, Today.AddDays(3), note: null,
            lines: [new(Paracetamol, 10), new(Paracetamol, 5)]));
    }

    [Fact]
    public void UpdateDraft_RemovesUpdatesAndAddsLinesByMedication()
    {
        var order = NewDraft(); // Paracetamol 10, Ibuprofen 5

        // Paracetamol stays with a new quantity, Ibuprofen is dropped, Amoxicillin is new.
        order.UpdateDraft(supplierId: 2, Today.AddDays(5), note: "  hitno  ",
            [new(Paracetamol, 30), new(Amoxicillin, 4)]);

        Assert.Equal(2, order.SupplierId);
        Assert.Equal("hitno", order.Note); // trimmed
        Assert.Equal(2, order.Items.Count);
        Assert.Equal(30, order.Items.Single(x => x.MedicationId == Paracetamol).OrderedQuantity);
        Assert.Equal(4, order.Items.Single(x => x.MedicationId == Amoxicillin).OrderedQuantity);
        Assert.DoesNotContain(order.Items, x => x.MedicationId == Ibuprofen);
    }

    [Fact]
    public void UpdateDraft_AfterSend_Throws()
    {
        var order = NewDraft();
        order.Send(NowUtc, Today);

        // Issue #12: editing only in Draft.
        Assert.Throws<MarketDomainException>(() =>
            order.UpdateDraft(supplierId: 1, Today.AddDays(3), note: null, [new(Paracetamol, 1)]));
        Assert.Equal(10, order.Items.Single(x => x.MedicationId == Paracetamol).OrderedQuantity); // unchanged
    }

    // === Send ===

    [Fact]
    public void Send_FromDraft_BecomesSentAndRecordsOrderedAt()
    {
        var order = NewDraft();

        order.Send(NowUtc, Today);

        Assert.Equal(PurchaseOrderStatus.Sent, order.Status);
        Assert.Equal(NowUtc, order.OrderedAt);
    }

    [Fact]
    public void Send_ExpectedToday_IsAllowed()
    {
        // The boundary of "ExpectedAt >= today": today itself is fine.
        var order = NewDraft(expectedAt: Today);

        order.Send(NowUtc, Today);

        Assert.Equal(PurchaseOrderStatus.Sent, order.Status);
    }

    [Fact]
    public void Send_WhenExpectedDateHasPassed_Throws()
    {
        // Saved as a draft with a date that was fine then, sent a day after that date.
        var order = NewDraft(expectedAt: Today);

        Assert.Throws<MarketDomainException>(() => order.Send(NowUtc.AddDays(1), Today.AddDays(1)));
        Assert.Equal(PurchaseOrderStatus.Draft, order.Status);
    }

    [Fact]
    public void Send_Twice_Throws()
    {
        var order = NewDraft();
        order.Send(NowUtc, Today);

        Assert.Throws<MarketDomainException>(() => order.Send(NowUtc, Today));
        Assert.Equal(NowUtc, order.OrderedAt); // the first send time is kept
    }

    [Fact]
    public void Send_Cancelled_Throws()
    {
        var order = NewDraft();
        order.Cancel();

        Assert.Throws<MarketDomainException>(() => order.Send(NowUtc, Today));
        Assert.Equal(PurchaseOrderStatus.Cancelled, order.Status);
    }

    // === Cancel ===

    [Fact]
    public void Cancel_FromDraft_BecomesCancelled()
    {
        var order = NewDraft();

        order.Cancel();

        Assert.Equal(PurchaseOrderStatus.Cancelled, order.Status);
    }

    [Fact]
    public void Cancel_FromSentWithNothingReceived_BecomesCancelled()
    {
        var order = NewDraft();
        order.Send(NowUtc, Today);

        order.Cancel();

        Assert.Equal(PurchaseOrderStatus.Cancelled, order.Status);
    }

    [Fact]
    public void Cancel_AfterPartialReceipt_Throws()
    {
        var order = NewDraft();
        order.Send(NowUtc, Today);
        order.RegisterReceipt(ItemId(order, Paracetamol), 4);

        // Goods are already on the shelf: the order can no longer be cancelled.
        Assert.Throws<MarketDomainException>(order.Cancel);
        Assert.Equal(PurchaseOrderStatus.PartiallyReceived, order.Status);
    }

    [Fact]
    public void Cancel_Twice_Throws()
    {
        var order = NewDraft();
        order.Cancel();

        Assert.Throws<MarketDomainException>(order.Cancel);
    }

    // === RegisterReceipt (first caller: goods receipt in #13) ===

    [Fact]
    public void RegisterReceipt_PartThenRest_GoesPartiallyReceivedThenReceived()
    {
        var order = NewDraft(); // Paracetamol 10, Ibuprofen 5
        order.Send(NowUtc, Today);

        order.RegisterReceipt(ItemId(order, Paracetamol), 10); // first line complete, second still open
        Assert.Equal(PurchaseOrderStatus.PartiallyReceived, order.Status);

        order.RegisterReceipt(ItemId(order, Ibuprofen), 2);
        Assert.Equal(PurchaseOrderStatus.PartiallyReceived, order.Status);

        order.RegisterReceipt(ItemId(order, Ibuprofen), 3); // everything received
        Assert.Equal(PurchaseOrderStatus.Received, order.Status);
        Assert.All(order.Items, item => Assert.Equal(item.OrderedQuantity, item.ReceivedQuantity));
    }

    [Fact]
    public void RegisterReceipt_MoreThanOrdered_Throws()
    {
        var order = NewDraft();
        order.Send(NowUtc, Today);
        order.RegisterReceipt(ItemId(order, Ibuprofen), 4); // 4 of 5

        // Over-delivery: 4 + 2 > 5.
        Assert.Throws<MarketDomainException>(() => order.RegisterReceipt(ItemId(order, Ibuprofen), 2));
        Assert.Equal(4, order.Items.Single(x => x.MedicationId == Ibuprofen).ReceivedQuantity); // unchanged
    }

    [Fact]
    public void RegisterReceipt_OnDraft_Throws()
    {
        var order = NewDraft();

        // Goods can only arrive for an order that was sent.
        Assert.Throws<MarketDomainException>(() => order.RegisterReceipt(ItemId(order, Paracetamol), 1));
    }

    [Fact]
    public void RegisterReceipt_AfterFullyReceived_Throws()
    {
        var order = NewDraft();
        order.Send(NowUtc, Today);
        order.RegisterReceipt(ItemId(order, Paracetamol), 10);
        order.RegisterReceipt(ItemId(order, Ibuprofen), 5);

        // Received is a final status.
        Assert.Throws<MarketDomainException>(() => order.RegisterReceipt(ItemId(order, Paracetamol), 1));
    }

    // === Number format ===

    [Theory]
    [InlineData(2026, 42, "PO-2026-00042")]
    [InlineData(2027, 1, "PO-2027-00001")]
    [InlineData(2027, 123456, "PO-2027-123456")] // past 99 999 the number simply gets longer
    public void FormatNumber_UsesYearAndFiveDigitCounter(int year, int sequenceValue, string expected)
    {
        Assert.Equal(expected, PurchaseOrderEntity.FormatNumber(year, sequenceValue));
    }

    // === Helpers ===

    /// <summary>
    /// A draft with two lines (Paracetamol 10, Ibuprofen 5). The lines get Ids 1 and 2 by hand, as the database would
    /// after saving, because RegisterReceipt finds a line by its Id.
    /// </summary>
    private static PurchaseOrderEntity NewDraft(DateOnly? expectedAt = null)
    {
        var order = PurchaseOrderEntity.CreateDraft(
            "PO-2026-00001",
            pharmacyId: 1,
            createdById: 1,
            supplierId: 1,
            expectedAt ?? Today.AddDays(3),
            note: null,
            lines: [new(Paracetamol, 10), new(Ibuprofen, 5)]);

        var id = 1;
        foreach (var item in order.Items)
            item.Id = id++;

        return order;
    }

    private static int ItemId(PurchaseOrderEntity order, int medicationId) =>
        order.Items.Single(x => x.MedicationId == medicationId).Id;
}
