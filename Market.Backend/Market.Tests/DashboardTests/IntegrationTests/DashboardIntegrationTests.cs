using Market.Application.Modules.CodeLists.DosageForms.Queries.Lookup;
using Market.Application.Modules.CodeLists.Manufacturers.Queries.Lookup;
using Market.Application.Modules.Suppliers.Queries.Lookup;
using Market.Application.Modules.Dashboard.Queries.Chain;
using Market.Application.Modules.Dashboard.Queries.Pharmacy;
using Market.Application.Modules.Settings.Common;
using Market.Domain.Entities.Identity;
using Market.Domain.Entities.PurchaseOrders;
using Market.Domain.Entities.Stock;
using Market.Domain.Entities.Transfers;
using Market.Domain.Entities.WriteOffs;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;

namespace Market.Tests.DashboardTests.IntegrationTests;

/// <summary>
/// Polica (#21): both dashboards through the real HTTP pipeline (policies, handlers, SQL aggregates on the InMemory test
/// database).
/// </summary>
/// <remarks>
/// Acceptance criteria covered here:
/// <list type="bullet">
/// <item>"every number matches": the pharmacy dashboard of a FRESH pharmacy is checked against exact expected values
/// (the test builds the data, so it knows every number); the chain dashboard, whose totals include the data of every
/// other test class, is checked against LINQ queries written straight on the test database;</item>
/// <item>"manager sees only their pharmacy": two pharmacies, each manager sees only their own figures;</item>
/// <item>"chart shows 12 months including zero months".</item>
/// </list>
/// Plus the roles (403) and the two list filters the cards link to (purchase orders open=true, transfers inProgress=true).
/// </remarks>
[Collection(IntegrationTestCollection.Name)]
public class DashboardIntegrationTests(CustomWebApplicationFactory<Program> factory)
{
    private const string Password = "Lozinka123";

    private static DateOnly Today => DateOnly.FromDateTime(
        TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, "Europe/Sarajevo"));

    private sealed record CreatedResponse(int Id);

    private sealed record PageResultDto<T>(List<T> Items, int TotalItems);

    private sealed record IdRow(int Id);

    // === Pharmacy dashboard: exact numbers, scoping, to-do ===

    [Fact]
    public async Task PharmacyDashboard_ShowsExactNumbers_OfTheOwnPharmacyOnly()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var settings = (await admin.GetFromJsonAsync<AppSettingsDto>("api/settings"))!;
        var medicationId = await NewMedicationAsync(admin);

        var (pharmacy, manager) = await NewPharmacyWithManagerAsync(admin, "P");
        var (other, otherManager) = await NewPharmacyWithManagerAsync(admin, "Q");

        // Stock of P, one stock item per level (the level dates come from the CURRENT Settings thresholds):
        var first = await SeedStockAsync(pharmacy, medicationId, Today.AddDays(settings.ExpiryAlertSecondThresholdDays + 1), 10, 2.00m); // First, 20.00
        await SeedStockAsync(pharmacy, medicationId, Today.AddDays(1), 4, 3.00m);                                   // Second, 12.00
        var expired = await SeedStockAsync(pharmacy, medicationId, Today.AddDays(-2), 5, 1.50m);                   // Expired, 7.50
        await SeedStockAsync(pharmacy, medicationId, Today.AddDays(settings.ExpiryAlertFirstThresholdDays + 30), 8, 2.50m); // no level, 20.00
        await SeedStockAsync(pharmacy, medicationId, Today.AddDays(settings.ExpiryAlertSecondThresholdDays + 2), 0, 2.00m); // First but 0 packs: not counted

        // Stock of Q (the other pharmacy): 10 packs at 2.00, the source of the incoming transfers.
        var otherStock = await SeedStockAsync(other, medicationId, Today.AddDays(settings.ExpiryAlertSecondThresholdDays + 5), 10, 2.00m);

        // To-do of P:
        // a pending write-off (P's manager proposes it),
        var reason = await NewReasonAsync(admin);
        Assert.Equal(HttpStatusCode.Created, (await manager.PostAsJsonAsync("api/write-offs",
            new { stockItemId = expired, writeOffReasonId = reason, quantity = 1, note = (string?)null })).StatusCode);

        // an incoming transfer waiting for P's approval, and an incoming shipment (requested, approved, shipped),
        await RequestTransferAsync(otherManager, otherStock, pharmacy, 2);
        var shipped = await RequestTransferAsync(otherManager, otherStock, pharmacy, 3);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsync($"api/transfers/{shipped}/approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await otherManager.PostAsync($"api/transfers/{shipped}/ship", null)).StatusCode);

        // an OUTGOING transfer of P (in progress for P, but not P's approval to give),
        await RequestTransferAsync(manager, first, other, 1);

        // a sent purchase order (waiting for receipt) and a draft (not open).
        await CreateOrderAsync(manager, send: true);
        await CreateOrderAsync(manager, send: false);

        var dashboard = (await manager.GetFromJsonAsync<GetPharmacyDashboardQueryDto>("api/dashboard/pharmacy"))!;

        Assert.Equal(pharmacy, dashboard.PharmacyId);
        Assert.Equal(59.50m, dashboard.Cards.StockValue); // 20 + 12 + 7.50 + 20
        Assert.Equal(1, dashboard.Cards.FirstLevelBatchCount); // the 0-pack one is not counted
        Assert.Equal(1, dashboard.Cards.SecondLevelBatchCount);
        Assert.Equal(7.50m, dashboard.Cards.ExpiredStockValue);
        Assert.Equal(1, dashboard.Cards.ExpiredBatchCount);
        Assert.Equal(1, dashboard.Cards.OpenPurchaseOrderCount);
        Assert.Equal(3, dashboard.Cards.TransfersInProgressCount); // requested in, shipped in, requested out

        Assert.Equal(1, dashboard.ToDo.PendingWriteOffCount);
        Assert.Equal(1, dashboard.ToDo.TransfersAwaitingApprovalCount);
        Assert.Equal(1, dashboard.ToDo.IncomingShipmentCount);
        Assert.Equal(1, dashboard.ToDo.PurchaseOrdersAwaitingReceiptCount);

        // Low stock: the same rule as the low stock list (#14) of the same manager.
        var lowStock = (await manager.GetFromJsonAsync<PageResultDto<IdRow>>("api/stock/low-stock?paging.pageSize=1"))!;
        Assert.Equal(lowStock.TotalItems, dashboard.LowStockCount);
        Assert.True(dashboard.LowStockTop.Count <= 5);
        Assert.All(dashboard.LowStockTop, x => Assert.Equal(pharmacy, x.PharmacyId));

        // Scoping: Q's manager sees only Q: 10 − 3 shipped = 7 packs at 2.00 = 14.00, and only the transfers of Q.
        var otherDashboard = (await otherManager.GetFromJsonAsync<GetPharmacyDashboardQueryDto>("api/dashboard/pharmacy"))!;
        Assert.Equal(other, otherDashboard.PharmacyId);
        Assert.Equal(14.00m, otherDashboard.Cards.StockValue);
        Assert.Equal(0, otherDashboard.ToDo.PendingWriteOffCount);
        Assert.Equal(1, otherDashboard.ToDo.TransfersAwaitingApprovalCount); // P's outgoing request, to Q
        Assert.Equal(0, otherDashboard.Cards.OpenPurchaseOrderCount);

        // The lists the cards link to show the same numbers (open=true, inProgress=true).
        var openOrders = (await manager.GetFromJsonAsync<PageResultDto<IdRow>>("api/purchase-orders?open=true"))!;
        Assert.Equal(dashboard.Cards.OpenPurchaseOrderCount, openOrders.TotalItems);
        var inProgress = (await manager.GetFromJsonAsync<PageResultDto<IdRow>>("api/transfers?inProgress=true"))!;
        Assert.Equal(dashboard.Cards.TransfersInProgressCount, inProgress.TotalItems);
    }

    // === Roles ===

    [Fact]
    public async Task Roles_AdminSeesTheChain_ManagerThePharmacy_PharmacistNeither()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var (pharmacy, manager) = await NewPharmacyWithManagerAsync(admin, "R");
        var pharmacist = await NewEmployeeAsync(admin, pharmacy, UserRole.Pharmacist, "Pharmacist");

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("api/dashboard/chain")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await manager.GetAsync("api/dashboard/pharmacy")).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("api/dashboard/chain")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("api/dashboard/pharmacy")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await pharmacist.GetAsync("api/dashboard/chain")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await pharmacist.GetAsync("api/dashboard/pharmacy")).StatusCode);
    }

    // === Chain dashboard: compared with queries on the database, 12 months ===

    [Fact]
    public async Task ChainDashboard_MatchesTheDatabase_AndHas12Months()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var medicationId = await NewMedicationAsync(admin);
        var (pharmacy, manager) = await NewPharmacyWithManagerAsync(admin, "S");

        // A pharmacy with 10 packs at 3.00 (30.00), of which 4 are written off and approved now: loss 12.00 this month,
        // stock value left 18.00.
        var stock = await SeedStockAsync(pharmacy, medicationId, Today.AddDays(-1), 10, 3.00m);
        var reason = await NewReasonAsync(admin);
        var propose = await manager.PostAsJsonAsync("api/write-offs",
            new { stockItemId = stock, writeOffReasonId = reason, quantity = 4, note = (string?)null });
        var writeOffId = (await propose.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsync($"api/write-offs/{writeOffId}/approve", null)).StatusCode);

        var dashboard = (await admin.GetFromJsonAsync<GetChainDashboardQueryDto>("api/dashboard/chain"))!;

        // The new pharmacy's row: exact.
        var row = Assert.Single(dashboard.Pharmacies, x => x.PharmacyId == pharmacy);
        Assert.Equal(18.00m, row.StockValue);
        Assert.Equal(12.00m, row.LossThisMonth);

        // 12 months, consecutive, the current month last; this month's total equals the last bar.
        Assert.Equal(12, dashboard.LossByMonth.Count);
        Assert.Equal(new DateOnly(Today.Year, Today.Month, 1), dashboard.LossByMonth[^1].Month);
        for (var i = 1; i < 12; i++)
            Assert.Equal(dashboard.LossByMonth[i - 1].Month.AddMonths(1), dashboard.LossByMonth[i].Month);
        Assert.Equal(dashboard.LossThisMonth, dashboard.LossByMonth[^1].Loss);

        // The chain cards against LINQ written straight on the database (the "manual query" of the acceptance criterion).
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
        var items = await db.StockItems.Select(x => new { x.Quantity, x.AverageUnitCost, x.Batch.ExpiryDate }).ToListAsync();

        Assert.Equal(items.Sum(x => x.Quantity * x.AverageUnitCost), dashboard.Cards.StockValue);
        Assert.Equal(items.Where(x => x.ExpiryDate <= Today).Sum(x => x.Quantity * x.AverageUnitCost), dashboard.Cards.ExpiredStockValue);
        Assert.Equal(items.Count(x => x.Quantity > 0 && x.ExpiryDate <= Today), dashboard.Cards.ExpiredBatchCount);
        Assert.Equal(await db.PurchaseOrders.CountAsync(x => x.Status == PurchaseOrderStatus.Sent || x.Status == PurchaseOrderStatus.PartiallyReceived),
            dashboard.Cards.OpenPurchaseOrderCount);
        Assert.Equal(await db.StockTransfers.CountAsync(x => x.Status == StockTransferStatus.Requested
                || x.Status == StockTransferStatus.Approved || x.Status == StockTransferStatus.Shipped),
            dashboard.Cards.TransfersInProgressCount);

        // This month's loss of the whole chain: approved write-offs since the start of the Sarajevo month.
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Sarajevo");
        var monthStartUtc = TimeZoneInfo.ConvertTimeToUtc(new DateTime(Today.Year, Today.Month, 1), zone);
        var approved = await db.WriteOffs
            .Where(x => x.Status == WriteOffStatus.Approved && x.ApprovedAt >= monthStartUtc)
            .Select(x => new { x.Quantity, x.UnitCostSnapshot })
            .ToListAsync();
        Assert.Equal(approved.Sum(x => x.Quantity * x.UnitCostSnapshot!.Value), dashboard.LossThisMonth);
    }

    // === Helpers ===

    /// <summary>A new pharmacy with a logged-in manager. The suffix only makes the manager's last name readable.</summary>
    private async Task<(int PharmacyId, HttpClient Manager)> NewPharmacyWithManagerAsync(HttpClient admin, string suffix)
    {
        var response = await admin.PostAsJsonAsync("api/pharmacies", new
        {
            name = "Apoteka Pregled " + suffix,
            code = $"D{Guid.NewGuid():N}"[..9].ToUpperInvariant(),
            address = "Titova 21",
            phone = "+387 33 111 821",
            cityId = 1
        });
        response.EnsureSuccessStatusCode();
        var pharmacyId = (await response.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;
        return (pharmacyId, await NewEmployeeAsync(admin, pharmacyId, UserRole.Manager, "Manager" + suffix));
    }

    private async Task<HttpClient> NewEmployeeAsync(HttpClient admin, int pharmacyId, UserRole role, string lastname)
    {
        var email = $"d{Guid.NewGuid():N}@polica.local";
        var response = await admin.PostAsJsonAsync("api/employees", new
        {
            firstname = "Test",
            lastname,
            email,
            role,
            pharmacyId,
            password = Password
        });
        response.EnsureSuccessStatusCode();
        return await factory.GetAuthenticatedClientAsync(email, Password);
    }

    /// <summary>An active over-the-counter medication WITHOUT a minimum (so it does not change other tests' low stock).</summary>
    private static async Task<int> NewMedicationAsync(HttpClient admin)
    {
        var name = "Pregled " + new string(Guid.NewGuid().ToString("N").Select(c => (char)('a' + c % 26)).Take(10).ToArray());
        var manufacturerId = (await admin.GetFromJsonAsync<List<ManufacturerLookupQueryDto>>("api/manufacturers/lookup"))!.First().Id;
        var dosageFormId = (await admin.GetFromJsonAsync<List<DosageFormLookupQueryDto>>("api/dosage-forms/lookup"))!.First().Id;

        var response = await admin.PostAsJsonAsync("api/medications", new
        {
            name,
            atcCode = "N02BE01",
            strength = "500 mg",
            packSize = 20,
            isPrescriptionOnly = false,
            minStockLevel = 0,
            manufacturerId,
            dosageFormId
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;
    }

    private static async Task<int> NewReasonAsync(HttpClient admin)
    {
        var response = await admin.PostAsJsonAsync("api/write-off-reasons",
            new { name = "Pregled " + Guid.NewGuid().ToString("N")[..10], requiresNote = false });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;
    }

    /// <summary>A transfer request (201); returns its Id.</summary>
    private static async Task<int> RequestTransferAsync(HttpClient manager, int stockItemId, int toPharmacyId, int quantity)
    {
        var response = await manager.PostAsJsonAsync("api/transfers",
            new { stockItemId, toPharmacyId, quantity, reason = "Pregled #21" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;
    }

    /// <summary>A purchase order of the manager's pharmacy with one line, sent or left as a draft.</summary>
    private static async Task CreateOrderAsync(HttpClient manager, bool send)
    {
        var supplierId = (await manager.GetFromJsonAsync<List<SupplierLookupQueryDto>>("api/suppliers/lookup"))!.First().Id;
        var medicationId = (await manager.GetFromJsonAsync<PageResultDto<IdRow>>("api/medications?isActive=true&paging.pageSize=1"))!.Items[0].Id;

        var create = await manager.PostAsJsonAsync("api/purchase-orders", new
        {
            supplierId,
            expectedAt = Today.AddDays(7),
            note = (string?)null,
            items = new[] { new { medicationId, orderedQuantity = 5 } }
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var orderId = (await create.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;

        if (send)
            Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsync($"api/purchase-orders/{orderId}/send", null)).StatusCode);
    }

    /// <summary>
    /// One batch and its stock item straight into the test database. quantity 0 = a stock item whose packs were all
    /// dispensed (received, then dispensed). Returns the stock item's Id.
    /// </summary>
    private async Task<int> SeedStockAsync(int pharmacyId, int medicationId, DateOnly expiry, int quantity, decimal unitCost)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();

        var batch = BatchEntity.Create(medicationId, $"D{Guid.NewGuid():N}"[..9], Today.AddDays(-400), expiry);
        var stock = StockItemEntity.Create(pharmacyId, batch);
        stock.Receive(Math.Max(quantity, 1), unitCost);
        if (quantity == 0)
            stock.Dispense(1);

        db.StockItems.Add(stock);
        await db.SaveChangesAsync();
        return stock.Id;
    }
}
