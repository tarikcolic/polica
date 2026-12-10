using Market.Domain.Entities.Dispensing;
using Market.Domain.Entities.PurchaseOrders;
using Market.Domain.Entities.Transfers;
using Market.Domain.Entities.WriteOffs;
using Market.Infrastructure.Common;
using Market.Infrastructure.Database.Seeders;

namespace Market.Tests.SeederTests;

/// <summary>
/// Polica (#22): builds ONE fresh InMemory database for <see cref="DemoDataSeederTests"/> (not the shared one of the
/// integration tests, which never gets the demo scenario): the schema with the required data, the base seed of
/// DynamicDataSeeder, then DemoDataSeeder. A class fixture, so the year of history is seeded once for all the tests
/// of the class (xUnit creates a new test class instance per test, but one fixture per class).
/// </summary>
public sealed class DemoSeedFixture : IAsyncLifetime
{
    public AppTimeProvider Clock { get; } = new("Europe/Sarajevo");

    public DbContextOptions<DatabaseContext> Options { get; } = new DbContextOptionsBuilder<DatabaseContext>()
        .UseInMemoryDatabase($"DemoSeed-{Guid.NewGuid():N}")
        .Options;

    public async Task InitializeAsync()
    {
        // The schema and the required data (HasData: cities, code lists, settings), then the base demo rows.
        await using (var ctx = new DatabaseContext(Options, Clock))
        {
            await ctx.Database.EnsureCreatedAsync();
            await DynamicDataSeeder.SeedAsync(ctx);
        }

        await SeedDemoAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>Runs the demo seeder (again) on this database.</summary>
    public Task SeedDemoAsync() =>
        DemoDataSeeder.SeedAsync(Options, Clock, new FakePurchaseOrderNumberGenerator(), new FakeDispenseNumberGenerator());
}

/// <summary>
/// Polica (#22): the checks of the acceptance criteria on the database the demo seeder filled (DemoSeedFixture).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>"Sum of StockMovement.QuantityChange per stock item equals its Quantity";</item>
/// <item>"Running the API twice does not duplicate data": a second run adds nothing;</item>
/// <item>"every screen has data": every purchase order, transfer and write-off status, approved write-offs in at least
/// six months, dispenses spread over 60 days with different totals per pharmacy, batches at every expiry level, the
/// staff of every pharmacy.</item>
/// </list>
/// </remarks>
public class DemoDataSeederTests(DemoSeedFixture fixture) : IClassFixture<DemoSeedFixture>
{
    private AppTimeProvider Clock => fixture.Clock;

    private DateOnly Today => DateOnly.FromDateTime(Clock.GetLocalNow().DateTime);

    [Fact]
    public async Task EveryStockItem_MovementsAddUpToItsQuantity_AndNoneIsNegative()
    {
        await using var ctx = NewContext();

        var quantities = await ctx.StockItems.ToDictionaryAsync(x => x.Id, x => x.Quantity);
        var movementSums = await ctx.StockMovements
            .GroupBy(x => x.StockItemId)
            .Select(g => new { StockItemId = g.Key, Sum = g.Sum(x => x.QuantityChange) })
            .ToDictionaryAsync(x => x.StockItemId, x => x.Sum);

        Assert.NotEmpty(quantities);
        Assert.All(quantities, x =>
        {
            Assert.True(x.Value >= 0);
            Assert.Equal(x.Value, movementSums.GetValueOrDefault(x.Key));
        });
    }

    [Fact]
    public async Task SecondRun_AddsNothing()
    {
        var before = await CountsAsync();

        await SeedDemoAsync();

        Assert.Equal(before, await CountsAsync());
    }

    [Fact]
    public async Task EveryPurchaseOrderAndTransferStatus_IsThere()
    {
        await using var ctx = NewContext();

        var orderStatuses = await ctx.PurchaseOrders.Select(x => x.Status).Distinct().ToListAsync();
        Assert.All(Enum.GetValues<PurchaseOrderStatus>(), status => Assert.Contains(status, orderStatuses));

        var transferStatuses = await ctx.StockTransfers.Select(x => x.Status).Distinct().ToListAsync();
        Assert.All(Enum.GetValues<StockTransferStatus>(), status => Assert.Contains(status, transferStatuses));

        var writeOffStatuses = await ctx.WriteOffs.Select(x => x.Status).Distinct().ToListAsync();
        Assert.All(Enum.GetValues<WriteOffStatus>(), status => Assert.Contains(status, writeOffStatuses));
    }

    [Fact]
    public async Task ApprovedWriteOffs_FallInAtLeastSixMonths_OfTheLastYear()
    {
        await using var ctx = NewContext();
        var zone = Clock.LocalTimeZone;

        var approvedAt = await ctx.WriteOffs
            .Where(x => x.Status == WriteOffStatus.Approved)
            .Select(x => x.ApprovedAt!.Value)
            .ToListAsync();

        var months = approvedAt
            .Select(x => TimeZoneInfo.ConvertTimeFromUtc(x, zone))
            .Select(x => new DateOnly(x.Year, x.Month, 1))
            .Distinct()
            .ToList();

        Assert.True(months.Count >= 6, $"approved write-offs in {months.Count} months");
        Assert.All(approvedAt, x => Assert.True(x <= DateTime.UtcNow && x > DateTime.UtcNow.AddYears(-1)));
    }

    [Fact]
    public async Task Dispenses_CoverTheLast60Days_WithDifferentConsumptionPerPharmacy()
    {
        await using var ctx = NewContext();
        var zone = Clock.LocalTimeZone;

        var dispenses = await ctx.Dispenses
            .Select(x => new { x.PharmacyId, x.DispensedAt, Packs = x.Items.Sum(i => i.Quantity) })
            .ToListAsync();

        var days = dispenses.Select(x => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(x.DispensedAt, zone))).ToList();
        Assert.True(days.Min() <= Today.AddDays(-55), "the oldest dispense is about 60 days ago");
        Assert.True(days.Max() >= Today.AddDays(-3), "there are dispenses up to the last days");
        Assert.True(days.Distinct().Count() >= 50, "dispenses on most days");

        // AP-02 sells about three times as much as AP-01 (DailyRates): the order #17 relies on.
        var packsPerPharmacy = dispenses.GroupBy(x => x.PharmacyId).ToDictionary(g => g.Key, g => g.Sum(x => x.Packs));
        var ap01 = await ctx.Pharmacies.Where(x => x.Code == "AP-01").Select(x => x.Id).SingleAsync();
        var ap02 = await ctx.Pharmacies.Where(x => x.Code == "AP-02").Select(x => x.Id).SingleAsync();
        Assert.True(packsPerPharmacy[ap02] > 2 * packsPerPharmacy[ap01]);
    }

    [Fact]
    public async Task Batches_ExistAtEveryExpiryLevel_WithPacksOnTheShelf()
    {
        await using var ctx = NewContext();
        var expiries = await ctx.StockItems
            .Where(x => x.Quantity > 0)
            .Select(x => x.Batch.ExpiryDate)
            .ToListAsync();

        Assert.Contains(expiries, x => x <= Today);                                          // already expired
        Assert.Contains(expiries, x => x > Today && x <= Today.AddDays(30));                  // Second level (+20)
        Assert.Contains(expiries, x => x > Today.AddDays(30) && x <= Today.AddDays(90));      // First level (+60)
        Assert.Contains(expiries, x => x > Today.AddDays(330));                               // about a year (+365)
    }

    [Fact]
    public async Task EveryPharmacy_HasAManagerAndTwoPharmacists()
    {
        await using var ctx = NewContext();
        var staff = await ctx.Users
            .Where(x => x.PharmacyId != null && x.Email.EndsWith("@polica.local"))
            .Select(x => new { x.PharmacyId, x.IsManager, x.IsEmployee })
            .ToListAsync();

        foreach (var pharmacyId in await ctx.Pharmacies.Select(x => x.Id).ToListAsync())
        {
            Assert.Single(staff, x => x.PharmacyId == pharmacyId && x.IsManager);
            Assert.Equal(2, staff.Count(x => x.PharmacyId == pharmacyId && x.IsEmployee));
        }

        Assert.InRange(await ctx.Medications.CountAsync(), 28, 32); // about 30
    }

    private DatabaseContext NewContext() => new(fixture.Options, Clock);

    private Task SeedDemoAsync() => fixture.SeedDemoAsync();

    /// <summary>Row counts of every table the demo seeder writes.</summary>
    private async Task<int[]> CountsAsync()
    {
        await using var ctx = NewContext();
        return
        [
            await ctx.Users.CountAsync(), await ctx.Medications.CountAsync(), await ctx.PurchaseOrders.CountAsync(),
            await ctx.Batches.CountAsync(), await ctx.StockItems.CountAsync(), await ctx.StockMovements.CountAsync(),
            await ctx.Dispenses.CountAsync(), await ctx.StockTransfers.CountAsync(), await ctx.WriteOffs.CountAsync()
        ];
    }
}
