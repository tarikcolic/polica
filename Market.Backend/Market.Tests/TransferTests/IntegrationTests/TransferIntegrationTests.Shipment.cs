using Market.Application.Modules.Transfers.Queries.List;
using Market.Domain.Entities.Dispensing;
using Market.Domain.Entities.Identity;
using Market.Domain.Entities.Stock;
using Market.Domain.Entities.Transfers;
using Market.Shared.Dtos;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;

namespace Market.Tests.TransferTests.IntegrationTests;

/// <summary>
/// Polica (#19): shipping and receipt of transfers through the real HTTP pipeline (the "PharmacyStaff" policy, handlers,
/// entity methods, MarketExceptionHandler) on the InMemory test database. The second file of the partial class: the
/// setup and helpers are in TransferIntegrationTests.cs.
/// </summary>
/// <remarks>
/// Acceptance criteria of #19 covered here:
/// <list type="bullet">
/// <item>shipped quantity disappears from source stock and from FEFO availability immediately;</item>
/// <item>received quantity appears in destination stock with the correct average cost;</item>
/// <item>the batch keeps its lot and expiry across pharmacies (the destination stock item points to the SAME Batch row);</item>
/// <item>the manual test of the issue: a dispense between Approve and Ship makes the shipment re-check the shelf.</item>
/// </list>
/// Not covered here: a ship and a dispense racing on the same RowVersion. The InMemory provider does not generate SQL
/// Server rowversion values, so it cannot reproduce two requests saving at the same moment; that check is manual on SQL
/// Server, as for the concurrent dispense in #15.
/// </remarks>
public partial class TransferIntegrationTests
{
    // === The main path ===

    [Fact]
    public async Task ShipThenReceive_MovesThePacks_FromSourceToANewDestinationStockItemOfTheSameBatch()
    {
        var setup = await NewSetupAsync(quantity: 20); // 20 packs at 2.00 KM in the source
        var admin = await factory.GetAuthenticatedClientAsync();
        var sourcePharmacist = await NewEmployeeAsync(admin, setup.Source, UserRole.Pharmacist, "SourcePharmacist");
        var destinationPharmacist = await NewEmployeeAsync(admin, setup.Destination, UserRole.Pharmacist, "DestPharmacist");
        var id = await ApprovedTransferAsync(setup, quantity: 8);

        // Ship: issue #19 lets the PHARMACIST of the source do it.
        Assert.Equal(HttpStatusCode.NoContent, (await sourcePharmacist.PostAsync($"{Url}/{id}/ship", null)).StatusCode);

        // The packs left the source at once; the destination has nothing yet: they are "in transit".
        Assert.Equal(12, await StockQuantityAsync(setup.StockItemId));
        var batchId = await BatchIdAsync(setup.StockItemId);
        Assert.Null(await FindStockItemAsync(setup.Destination, batchId));

        // In transit = Shipped, visible on the destination's INCOMING tab with who shipped it and when.
        var inTransit = await SingleAsync(setup.DestinationManager, $"?direction={(int)TransferDirection.Incoming}", id);
        Assert.Equal(StockTransferStatus.Shipped, inTransit.Status);
        Assert.Equal("Test SourcePharmacist", inTransit.ShippedByName);
        Assert.NotNull(inTransit.ShippedAt);
        Assert.Null(inTransit.ReceivedAt);

        // Receive: the destination's pharmacist.
        Assert.Equal(HttpStatusCode.NoContent, (await destinationPharmacist.PostAsync($"{Url}/{id}/receive", null)).StatusCode);

        // A NEW stock item in the destination for the SAME Batch row (same lot, same expiry), at the source's cost.
        var destination = await FindStockItemAsync(setup.Destination, batchId);
        Assert.NotNull(destination);
        Assert.Equal(8, destination.Quantity);
        Assert.Equal(2.00m, destination.AverageUnitCost);
        Assert.Equal(12, await StockQuantityAsync(setup.StockItemId)); // the source is not touched again

        var received = await SingleAsync(setup.SourceManager, $"?direction={(int)TransferDirection.Outgoing}", id);
        Assert.Equal(StockTransferStatus.Received, received.Status);
        Assert.Equal("Test DestPharmacist", received.ReceivedByName);
        Assert.NotNull(received.ReceivedAt);

        // The stock log: −8 on the source (TransferOut), +8 on the destination (TransferIn), both linked to the transfer,
        // and the transfer keeps the cost it travelled with.
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
        var movements = await db.StockMovements.Where(x => x.StockTransferId == id).ToListAsync();
        Assert.Equal(2, movements.Count);

        var outMovement = Assert.Single(movements, x => x.Type == StockMovementType.TransferOut);
        Assert.Equal(setup.StockItemId, outMovement.StockItemId);
        Assert.Equal(-8, outMovement.QuantityChange);

        var inMovement = Assert.Single(movements, x => x.Type == StockMovementType.TransferIn);
        Assert.Equal(destination.Id, inMovement.StockItemId);
        Assert.Equal(8, inMovement.QuantityChange);

        Assert.Equal(2.00m, (await db.StockTransfers.SingleAsync(x => x.Id == id)).UnitCostSnapshot);
    }

    [Fact]
    public async Task Receive_IntoExistingStockOfTheSameBatch_RecomputesTheAverageCost()
    {
        var setup = await NewSetupAsync(quantity: 20); // 2.00 KM per pack in the source
        var batchId = await BatchIdAsync(setup.StockItemId);

        // The destination already holds 10 packs of the SAME lot at 4.00 KM (e.g. from an earlier transfer).
        var existingId = await SeedStockOfBatchAsync(setup.Destination, batchId, quantity: 10, unitCost: 4.00m);

        var id = await ApprovedTransferAsync(setup, quantity: 10);
        Assert.Equal(HttpStatusCode.NoContent, (await setup.SourceManager.PostAsync($"{Url}/{id}/ship", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await setup.DestinationManager.PostAsync($"{Url}/{id}/receive", null)).StatusCode);

        // The same row grew (unique PharmacyId + BatchId): (10·4.00 + 10·2.00) / 20 = 3.00 KM.
        var destination = await FindStockItemAsync(setup.Destination, batchId);
        Assert.NotNull(destination);
        Assert.Equal(existingId, destination.Id);
        Assert.Equal(20, destination.Quantity);
        Assert.Equal(3.00m, destination.AverageUnitCost);
    }

    // === Availability: the manual test of the issue and the FEFO criterion ===

    [Fact]
    public async Task DispenseBetweenApproveAndShip_ShipIsRefused_AndNothingChanges()
    {
        var setup = await NewSetupAsync(quantity: 10);
        var admin = await factory.GetAuthenticatedClientAsync();
        var sourcePharmacist = await NewEmployeeAsync(admin, setup.Source, UserRole.Pharmacist, "SourcePharmacist");
        var id = await ApprovedTransferAsync(setup, quantity: 8);

        // The approved packs are still on the shelf and still dispensable (a transfer is a promise, not a reservation).
        Assert.Equal(HttpStatusCode.Created, (await DispenseAsync(sourcePharmacist, setup.MedicationId, 5)).StatusCode);
        Assert.Equal(5, await StockQuantityAsync(setup.StockItemId));

        // Ship re-checks the shelf: 5 left, the transfer is for 8 → 409, with the number in the message.
        var ship = await sourcePharmacist.PostAsync($"{Url}/{id}/ship", null);
        Assert.Equal(HttpStatusCode.Conflict, ship.StatusCode);
        Assert.Contains("5", (await ship.Content.ReadFromJsonAsync<ErrorDto>())!.Message);

        // Nothing was written: the stock, the status and the log are as before.
        Assert.Equal(5, await StockQuantityAsync(setup.StockItemId));
        Assert.Equal(StockTransferStatus.Approved,
            (await SingleAsync(setup.SourceManager, $"?direction={(int)TransferDirection.Outgoing}", id)).Status);
        Assert.Equal(0, await MovementCountAsync(id));

        // The way out: the source manager cancels it (and may request a smaller one).
        Assert.Equal(HttpStatusCode.NoContent, (await setup.SourceManager.PostAsync($"{Url}/{id}/cancel", null)).StatusCode);
    }

    [Fact]
    public async Task ShippedPacks_LeaveFefoAvailabilityImmediately()
    {
        var setup = await NewSetupAsync(quantity: 10);
        var admin = await factory.GetAuthenticatedClientAsync();
        var sourcePharmacist = await NewEmployeeAsync(admin, setup.Source, UserRole.Pharmacist, "SourcePharmacist");
        var id = await ApprovedTransferAsync(setup, quantity: 6);

        Assert.Equal(HttpStatusCode.NoContent, (await sourcePharmacist.PostAsync($"{Url}/{id}/ship", null)).StatusCode);

        // Only 4 packs are left for FEFO: 5 is refused (400 on the line's quantity), 4 is dispensed.
        var tooMany = await DispenseAsync(sourcePharmacist, setup.MedicationId, 5);
        await AssertSingleFieldErrorAsync(tooMany, "lines[0].quantity");
        Assert.Equal(HttpStatusCode.Created, (await DispenseAsync(sourcePharmacist, setup.MedicationId, 4)).StatusCode);
        Assert.Equal(0, await StockQuantityAsync(setup.StockItemId));
    }

    // === Roles: ship by the SOURCE's staff, receive by the DESTINATION's staff ===

    [Fact]
    public async Task ShipAndReceive_OnlyByStaffOfTheRightPharmacy()
    {
        var setup = await NewSetupAsync(quantity: 20);
        var admin = await factory.GetAuthenticatedClientAsync();
        var sourcePharmacist = await NewEmployeeAsync(admin, setup.Source, UserRole.Pharmacist, "SourcePharmacist");
        var destinationPharmacist = await NewEmployeeAsync(admin, setup.Destination, UserRole.Pharmacist, "DestPharmacist");
        var otherManager = await NewEmployeeAsync(admin, await NewPharmacyAsync(admin), UserRole.Manager, "Other");
        var id = await ApprovedTransferAsync(setup, quantity: 5);

        // Ship: the destination's staff and a stranger → the handler's check; the administrator → the policy. All 403.
        foreach (var client in new[] { setup.DestinationManager, destinationPharmacist, otherManager, admin })
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"{Url}/{id}/ship", null)).StatusCode);
        Assert.Equal(20, await StockQuantityAsync(setup.StockItemId));

        // The source MANAGER may ship too (pharmacist or manager, issue #19).
        Assert.Equal(HttpStatusCode.NoContent, (await setup.SourceManager.PostAsync($"{Url}/{id}/ship", null)).StatusCode);

        // Receive: the source's staff, a stranger and the administrator → 403.
        foreach (var client in new[] { setup.SourceManager, sourcePharmacist, otherManager, admin })
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"{Url}/{id}/receive", null)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await destinationPharmacist.PostAsync($"{Url}/{id}/receive", null)).StatusCode);
    }

    // === Invalid transitions (409) ===

    [Fact]
    public async Task ShipAndReceive_InvalidTransitions_Return409()
    {
        var setup = await NewSetupAsync(quantity: 20);

        // Still Requested: cannot be shipped; Approved: cannot be received yet.
        var requested = await RequestAsync(setup.SourceManager, setup.StockItemId, setup.Destination, 3, "razlog");
        Assert.Equal(HttpStatusCode.Conflict, (await setup.SourceManager.PostAsync($"{Url}/{requested}/ship", null)).StatusCode);

        var id = await ApprovedTransferAsync(setup, quantity: 4);
        Assert.Equal(HttpStatusCode.Conflict, (await setup.DestinationManager.PostAsync($"{Url}/{id}/receive", null)).StatusCode);

        // Shipped: not a second time, and no cancel any more (the packs are on the road).
        Assert.Equal(HttpStatusCode.NoContent, (await setup.SourceManager.PostAsync($"{Url}/{id}/ship", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await setup.SourceManager.PostAsync($"{Url}/{id}/ship", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await setup.SourceManager.PostAsync($"{Url}/{id}/cancel", null)).StatusCode);
        Assert.Equal(16, await StockQuantityAsync(setup.StockItemId)); // taken off only once

        // Received: not a second time.
        Assert.Equal(HttpStatusCode.NoContent, (await setup.DestinationManager.PostAsync($"{Url}/{id}/receive", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await setup.DestinationManager.PostAsync($"{Url}/{id}/receive", null)).StatusCode);
        Assert.Equal(2, await MovementCountAsync(id)); // one TransferOut, one TransferIn

        Assert.Equal(HttpStatusCode.NotFound, (await setup.SourceManager.PostAsync($"{Url}/999999999/ship", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await setup.DestinationManager.PostAsync($"{Url}/999999999/receive", null)).StatusCode);
    }

    // === Expiry alerts (#16): "source stock item reaches zero → Resolution = Transferred" ===

    [Fact]
    public async Task ShippingTheLastPacks_ResolvesTheOpenAlerts_AsTransferred()
    {
        var setup = await NewSetupAsync(quantity: 10); // 25 days to expiry: a Second-level alert
        await SeedOpenAlertAsync(setup.StockItemId);

        // 4 of 10 shipped: packs are left on the shelf, the alert stays open.
        var first = await ApprovedTransferAsync(setup, quantity: 4);
        Assert.Equal(HttpStatusCode.NoContent, (await setup.SourceManager.PostAsync($"{Url}/{first}/ship", null)).StatusCode);
        Assert.All(await AlertResolutionsAsync(setup.StockItemId), x => Assert.Equal(ExpiryAlertResolution.None, x));

        // The other 6: the shelf is empty → Transferred.
        var second = await ApprovedTransferAsync(setup, quantity: 6);
        Assert.Equal(HttpStatusCode.NoContent, (await setup.SourceManager.PostAsync($"{Url}/{second}/ship", null)).StatusCode);
        Assert.Equal(0, await StockQuantityAsync(setup.StockItemId));
        Assert.All(await AlertResolutionsAsync(setup.StockItemId), x => Assert.Equal(ExpiryAlertResolution.Transferred, x));
    }

    // === Helpers of the #19 tests (the shared ones are in TransferIntegrationTests.cs) ===

    /// <summary>Requests a transfer of the setup's batch to its destination and approves it; returns its Id.</summary>
    private static async Task<int> ApprovedTransferAsync(Setup setup, int quantity)
    {
        var id = await RequestAsync(setup.SourceManager, setup.StockItemId, setup.Destination, quantity, "Rok ističe");
        Assert.Equal(HttpStatusCode.NoContent, (await setup.DestinationManager.PostAsync($"{Url}/{id}/approve", null)).StatusCode);
        return id;
    }

    /// <summary>An over-the-counter dispense of one medication in the user's own pharmacy (FEFO picks the batch).</summary>
    private static Task<HttpResponseMessage> DispenseAsync(HttpClient pharmacist, int medicationId, int quantity) =>
        pharmacist.PostAsJsonAsync("api/dispenses", new
        {
            type = DispenseType.OverTheCounter,
            prescriptionNumber = (string?)null,
            lines = new[] { new { medicationId, quantity } }
        });

    /// <summary>Packs on the shelf of a stock item, read straight from the test database.</summary>
    private async Task<int> StockQuantityAsync(int stockItemId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
        return await db.StockItems.Where(x => x.Id == stockItemId).Select(x => x.Quantity).SingleAsync();
    }

    /// <summary>The batch of a stock item (to find the same batch in the destination).</summary>
    private async Task<int> BatchIdAsync(int stockItemId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
        return await db.StockItems.Where(x => x.Id == stockItemId).Select(x => x.BatchId).SingleAsync();
    }

    /// <summary>The stock item of (pharmacy, batch), or null when the pharmacy has never held this batch.</summary>
    private async Task<StockItemEntity?> FindStockItemAsync(int pharmacyId, int batchId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
        return await db.StockItems.AsNoTracking().SingleOrDefaultAsync(x => x.PharmacyId == pharmacyId && x.BatchId == batchId);
    }

    /// <summary>How many stock movements are linked to the transfer (0, 1 after Ship, 2 after Receive).</summary>
    private async Task<int> MovementCountAsync(int transferId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
        return await db.StockMovements.CountAsync(x => x.StockTransferId == transferId);
    }

    /// <summary>A stock item of an EXISTING batch in another pharmacy, with packs at the given cost; returns its Id.</summary>
    private async Task<int> SeedStockOfBatchAsync(int pharmacyId, int batchId, int quantity, decimal unitCost)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();

        var batch = await db.Batches.SingleAsync(x => x.Id == batchId);
        var stock = StockItemEntity.Create(pharmacyId, batch);
        stock.Receive(quantity, unitCost);

        db.StockItems.Add(stock);
        await db.SaveChangesAsync();
        return stock.Id;
    }

    /// <summary>An open, unacknowledged Second-level alert for the stock item, as the hourly job would raise it (#16).</summary>
    private async Task SeedOpenAlertAsync(int stockItemId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
        db.ExpiryAlerts.Add(ExpiryAlertEntity.Raise(stockItemId, ExpiryAlertLevel.Second, DateTime.UtcNow));
        await db.SaveChangesAsync();
    }

    /// <summary>The Resolution of every alert of the stock item (at least one, the seeded one).</summary>
    private async Task<List<ExpiryAlertResolution>> AlertResolutionsAsync(int stockItemId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
        var resolutions = await db.ExpiryAlerts
            .Where(x => x.StockItemId == stockItemId)
            .Select(x => x.Resolution)
            .ToListAsync();
        Assert.NotEmpty(resolutions);
        return resolutions;
    }
}
