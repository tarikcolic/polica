using Market.Domain.Entities.Stock;

namespace Market.Tests.DispenseTests.UnitTests;

/// <summary>
/// Polica (#15): the FEFO allocator (FefoAllocator.Allocate), tested directly in the Domain: no database, no HTTP, a fixed
/// "today". REQUIRED unit tests of issue #15 (they count toward the course minimum of 2):
/// spans two batches in order; skips expired and recalled; insufficient stock fails; tie-break by lot.
/// </summary>
/// <remarks>
/// The candidates are plain values (FefoCandidate), the same thing the handler builds from the pharmacy's stock items.
/// They are deliberately passed in a SHUFFLED order in most tests, so a test only passes if the allocator sorts them
/// itself, instead of relying on the order of the input.
/// </remarks>
public class FefoAllocatorUnitTests
{
    /// <summary>A fixed "today", so the results never depend on the day the tests run.</summary>
    private static readonly DateOnly Today = new(2026, 12, 9);

    // === The four required cases ===

    [Fact]
    public void RequestSpanningTwoBatches_TakesEarlierExpiryFirst_ThenTheRestFromTheNext()
    {
        // Lot LATE expires later and is listed first: the allocator must still start with EARLY.
        var candidates = new[]
        {
            Candidate(stockItemId: 1, lot: "LATE", expiresInDays: 300, quantity: 10),
            Candidate(stockItemId: 2, lot: "EARLY", expiresInDays: 40, quantity: 2)
        };

        var result = FefoAllocator.Allocate(candidates, requestedQuantity: 5, Today);

        // All 2 packs of the earlier lot, then the missing 3 from the later one, in that order.
        Assert.True(result.IsSuccess);
        Assert.Equal(
            new[] { new FefoAllocation(2, 2), new FefoAllocation(1, 3) },
            result.Allocations);
        Assert.Equal(12, result.Available);
    }

    [Fact]
    public void ExpiredAndRecalledBatches_AreNeverAllocated_EvenWhenTheyExpireFirst()
    {
        var candidates = new[]
        {
            Candidate(stockItemId: 1, lot: "OK", expiresInDays: 200, quantity: 4),
            Candidate(stockItemId: 2, lot: "EXPIRED", expiresInDays: -10, quantity: 50), // expired 10 days ago
            Candidate(stockItemId: 3, lot: "TODAY", expiresInDays: 0, quantity: 50), // expires today = expired (see IsUsable)
            Candidate(stockItemId: 4, lot: "RECALLED", expiresInDays: 30, quantity: 50, isRecalled: true)
        };

        var result = FefoAllocator.Allocate(candidates, requestedQuantity: 4, Today);

        // Only the usable lot, although the other three would come first by expiry and have far more packs.
        Assert.True(result.IsSuccess);
        Assert.Equal(new FefoAllocation(1, 4), Assert.Single(result.Allocations));
        Assert.Equal(4, result.Available); // the 150 unusable packs are not counted as available
    }

    [Fact]
    public void InsufficientUsableStock_Fails_AndAllocatesNothing()
    {
        var candidates = new[]
        {
            Candidate(stockItemId: 1, lot: "A", expiresInDays: 60, quantity: 3),
            Candidate(stockItemId: 2, lot: "B", expiresInDays: 90, quantity: 4),
            Candidate(stockItemId: 3, lot: "OLD", expiresInDays: -1, quantity: 20) // expired: does not help
        };

        var result = FefoAllocator.Allocate(candidates, requestedQuantity: 8, Today);

        // 7 usable packs < 8 requested → failure, and NOT a partial allocation of the 7 (issue #15: no partial).
        Assert.False(result.IsSuccess);
        Assert.Empty(result.Allocations);
        Assert.Equal(8, result.RequestedQuantity);
        Assert.Equal(7, result.Available);
    }

    [Fact]
    public void SameExpiryDate_TieBrokenByLotNumber()
    {
        // Three lots expiring on the SAME day, listed out of order; the lot number decides (ordinal comparison).
        var candidates = new[]
        {
            Candidate(stockItemId: 1, lot: "C300", expiresInDays: 120, quantity: 2),
            Candidate(stockItemId: 2, lot: "A100", expiresInDays: 120, quantity: 2),
            Candidate(stockItemId: 3, lot: "B200", expiresInDays: 120, quantity: 2)
        };

        var result = FefoAllocator.Allocate(candidates, requestedQuantity: 3, Today);

        // A100 fully, then 1 from B200; C300 untouched. The same input always gives the same answer.
        Assert.True(result.IsSuccess);
        Assert.Equal(
            new[] { new FefoAllocation(2, 2), new FefoAllocation(3, 1) },
            result.Allocations);
    }

    // === Extra boundaries and guards ===

    [Fact]
    public void BatchExpiringTomorrow_IsStillUsable()
    {
        // The boundary of IsUsable from the other side: 1 day left → usable (0 days left → expired, test above).
        var result = FefoAllocator.Allocate(
            [Candidate(stockItemId: 7, lot: "L1", expiresInDays: 1, quantity: 1)], requestedQuantity: 1, Today);

        Assert.True(result.IsSuccess);
        Assert.Equal(new FefoAllocation(7, 1), Assert.Single(result.Allocations));
    }

    [Fact]
    public void ExactlyAllAvailable_TakesEverything_AndEmptyBatchesAreSkipped()
    {
        var candidates = new[]
        {
            Candidate(stockItemId: 1, lot: "EMPTY", expiresInDays: 10, quantity: 0), // nothing on the shelf
            Candidate(stockItemId: 2, lot: "X", expiresInDays: 20, quantity: 3),
            Candidate(stockItemId: 3, lot: "Y", expiresInDays: 30, quantity: 2)
        };

        var result = FefoAllocator.Allocate(candidates, requestedQuantity: 5, Today);

        Assert.True(result.IsSuccess);
        Assert.Equal(new[] { new FefoAllocation(2, 3), new FefoAllocation(3, 2) }, result.Allocations);
        Assert.Equal(5, result.Allocations.Sum(x => x.Quantity)); // the allocations add up to the request
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void NonPositiveRequest_Throws(int requested)
    {
        // A caller bug (the validator already returns a readable 400 for it), so the function fails loudly.
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FefoAllocator.Allocate([Candidate(1, "A", 10, 5)], requested, Today));
    }

    /// <summary>A batch that expires <paramref name="expiresInDays"/> days after <see cref="Today"/>.</summary>
    private static FefoCandidate Candidate(
        int stockItemId, string lot, int expiresInDays, int quantity, bool isRecalled = false) =>
        new(stockItemId, Today.AddDays(expiresInDays), lot, isRecalled, quantity);
}
