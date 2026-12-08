using Market.Application.Modules.Medications.Queries.List;
using Market.Application.Modules.PurchaseOrders.Queries.GetById;
using Market.Application.Modules.Suppliers.Queries.Lookup;
using Market.Domain.Entities.Identity;
using Market.Domain.Entities.PurchaseOrders;
using Market.Domain.Entities.Stock;
using Market.Shared.Dtos;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;

namespace Market.Tests.GoodsReceiptTests.IntegrationTests;

/// <summary>
/// Polica (#13): goods receipt by batch through the real HTTP pipeline (routing, JWT, the "PharmacyStaff" policy,
/// validator, handler, entity methods, MarketExceptionHandler) on the InMemory test database.
/// </summary>
/// <remarks>
/// Covers the acceptance criteria of #13: partial receipt keeps the order open and a full one closes it; a second
/// receipt of the same lot increases the SAME stock item and recomputes the average; a short shelf life and an
/// over-delivery are rejected; if any row fails nothing is saved; plus the deferred pharmacy rule from #7.
/// Stock is checked directly in the database (a scope of the test server's DatabaseContext): the stock screen comes in
/// #14. Every test uses its own lot numbers (Guid), because all tests share one database.
/// The expiry dates are far in the future (≈ 4 years), so they pass the minimum shelf life whatever another test
/// leaves in Settings (at most 1825 days).
/// </remarks>
[Collection(IntegrationTestCollection.Name)]
public class GoodsReceiptIntegrationTests(CustomWebApplicationFactory<Program> factory)
{
    private const string OrdersUrl = "api/purchase-orders";
    private const string Password = "Lozinka123";

    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);
    private static readonly DateOnly MadeLastMonth = Today.AddDays(-30);
    private static readonly DateOnly ExpiresIn4Years = Today.AddDays(1500);

    private sealed record CreatedResponse(int Id);
    private sealed record PageResultDto<T>(List<T> Items);

    // === The flow ===

    [Fact]
    public async Task PartialThenRest_SameLotTwice_OneStockItemWithWeightedAverage_OrderReceived()
    {
        var manager = await SeededManagerAsync(); // AP-01
        var pharmacist = await SeededPharmacistAsync(); // also AP-01
        var (orderId, lineA, lineB) = await CreateSentOrderAsync(manager, quantityA: 10, quantityB: 5);
        var lot = NewLot();

        // 1st delivery: 4 of 10 packs of A in lot L, at 2.00 KM → the order stays open.
        var first = await pharmacist.PostAsJsonAsync(ReceiptsUrl(orderId),
            ReceiptBody("OTP-1", Row(lineA, lot, 4, 2.00m)));
        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);

        var afterFirst = await GetOrderAsync(manager, orderId);
        Assert.Equal(PurchaseOrderStatus.PartiallyReceived, afterFirst.Status);
        Assert.Equal(4, afterFirst.Items.Single(x => x.Id == lineA).ReceivedQuantity);

        // 2nd delivery: the remaining 6 of A in the SAME lot at 3.00 KM, and all 5 of B → the order is complete.
        var second = await pharmacist.PostAsJsonAsync(ReceiptsUrl(orderId),
            ReceiptBody("OTP-2", Row(lineA, lot, 6, 3.00m), Row(lineB, NewLot(), 5, 1.50m)));
        Assert.Equal(HttpStatusCode.NoContent, second.StatusCode);

        var afterSecond = await GetOrderAsync(manager, orderId);
        Assert.Equal(PurchaseOrderStatus.Received, afterSecond.Status);
        Assert.Equal(3, afterSecond.Receipts.Count); // three receipt rows in total, shown on the detail page

        // The same lot twice → ONE batch and ONE stock item in AP-01, 10 packs, average (4·2 + 6·3) / 10 = 2.6.
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
        var batches = await db.Batches.Where(x => x.LotNumber == lot).ToListAsync();
        var stock = await db.StockItems.Where(x => x.BatchId == batches.Single().Id).ToListAsync();
        Assert.Equal(10, Assert.Single(stock).Quantity);
        Assert.Equal(2.6m, stock[0].AverageUnitCost);

        // One StockMovement (Receipt) per batch row, and their sum equals the stock quantity.
        var movements = await db.StockMovements.Where(x => x.StockItemId == stock[0].Id).ToListAsync();
        Assert.Equal(2, movements.Count);
        Assert.All(movements, x => Assert.Equal(StockMovementType.Receipt, x.Type));
        Assert.Equal(10, movements.Sum(x => x.QuantityChange));
    }

    // === Rejections (and nothing saved) ===

    [Fact]
    public async Task ShortShelfLife_Returns400OnThatRow_AndNothingIsSaved()
    {
        var manager = await SeededManagerAsync();
        var (orderId, lineA, lineB) = await CreateSentOrderAsync(manager, quantityA: 10, quantityB: 5);
        var goodLot = NewLot();

        // Row 0 is fine; row 1 expires in 10 days (far below the minimum shelf life from Settings).
        var response = await manager.PostAsJsonAsync(ReceiptsUrl(orderId), ReceiptBody("OTP-3",
            Row(lineA, goodLot, 10, 2.00m),
            Row(lineB, NewLot(), 5, 1.00m, expiry: Today.AddDays(10))));

        await AssertSingleFieldErrorAsync(response, "rows[1].expiryDate");

        // Acceptance criterion: if any row fails, nothing is saved, not even the good row.
        var order = await GetOrderAsync(manager, orderId);
        Assert.Equal(PurchaseOrderStatus.Sent, order.Status);
        Assert.All(order.Items, x => Assert.Equal(0, x.ReceivedQuantity));
        Assert.Empty(order.Receipts);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
        Assert.False(await db.Batches.AnyAsync(x => x.LotNumber == goodLot));
    }

    [Fact]
    public async Task OverDelivery_AcrossTwoRowsOfOneLine_Returns400()
    {
        var manager = await SeededManagerAsync();
        var (orderId, lineA, _) = await CreateSentOrderAsync(manager, quantityA: 10, quantityB: 5);

        // Two lots for line A: 6 + 5 = 11 > 10 ordered. The error is on the last row of that line.
        var response = await manager.PostAsJsonAsync(ReceiptsUrl(orderId), ReceiptBody("OTP-4",
            Row(lineA, NewLot(), 6, 2.00m),
            Row(lineA, NewLot(), 5, 2.00m)));

        await AssertSingleFieldErrorAsync(response, "rows[1].quantity");
    }

    [Fact]
    public async Task KnownLotWithOtherExpiry_Returns400()
    {
        var manager = await SeededManagerAsync();
        var (orderId, lineA, _) = await CreateSentOrderAsync(manager, quantityA: 10, quantityB: 5);
        var lot = NewLot();

        await manager.PostAsJsonAsync(ReceiptsUrl(orderId), ReceiptBody("OTP-5", Row(lineA, lot, 2, 2.00m)));

        // The same lot again, but with an expiry one day later than the stored one: a lot has one expiry date.
        var response = await manager.PostAsJsonAsync(ReceiptsUrl(orderId),
            ReceiptBody("OTP-6", Row(lineA, lot.ToLowerInvariant(), 2, 2.00m, expiry: ExpiresIn4Years.AddDays(1))));

        await AssertSingleFieldErrorAsync(response, "rows[0].expiryDate");
    }

    [Fact]
    public async Task DraftOrder_Returns409()
    {
        var manager = await SeededManagerAsync();
        var (orderId, lineA, _) = await CreateOrderAsync(manager, quantityA: 3, quantityB: 3, send: false);

        var response = await manager.PostAsJsonAsync(ReceiptsUrl(orderId), ReceiptBody("OTP-7", Row(lineA, NewLot(), 3, 1m)));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    // === Authorization ===

    [Fact]
    public async Task Administrator_AndStaffOfAnotherPharmacy_GetForbidden()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var manager = await SeededManagerAsync();
        var (orderId, lineA, _) = await CreateSentOrderAsync(manager, quantityA: 3, quantityB: 3);
        var body = ReceiptBody("OTP-8", Row(lineA, NewLot(), 1, 1m));

        // "PharmacyStaff" policy: the administrator has no pharmacy and does not receive goods.
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsJsonAsync(ReceiptsUrl(orderId), body)).StatusCode);

        // A pharmacist of another pharmacy: 403 from the handler (the order is AP-01's).
        var (_, otherStaff) = await NewPharmacyWithStaffAsync(admin, UserRole.Pharmacist);
        Assert.Equal(HttpStatusCode.Forbidden, (await otherStaff.PostAsJsonAsync(ReceiptsUrl(orderId), body)).StatusCode);
    }

    // === Deferred rule from #7 ===

    [Fact]
    public async Task PharmacyWithStock_CannotBeDeactivated()
    {
        var admin = await factory.GetAuthenticatedClientAsync();

        // A new pharmacy with its own manager, so the test does not depend on AP-01's stock.
        var (pharmacyId, manager) = await NewPharmacyWithStaffAsync(admin, UserRole.Manager);
        var (orderId, lineA, _) = await CreateSentOrderAsync(manager, quantityA: 3, quantityB: 3);
        Assert.Equal(HttpStatusCode.NoContent,
            (await manager.PostAsJsonAsync(ReceiptsUrl(orderId), ReceiptBody("OTP-9", Row(lineA, NewLot(), 3, 1m)))).StatusCode);

        // It now holds 3 packs → deactivation is refused (409).
        Assert.Equal(HttpStatusCode.Conflict,
            (await admin.PostAsync($"api/pharmacies/{pharmacyId}/deactivate", null)).StatusCode);
    }

    // === Helpers ===

    private static string ReceiptsUrl(int orderId) => $"{OrdersUrl}/{orderId}/receipts";

    /// <summary>A lot number no other test uses, e.g. "T3F9A1C2B".</summary>
    private static string NewLot() => $"T{Guid.NewGuid():N}"[..9].ToUpperInvariant();

    private static object ReceiptBody(string deliveryNote, params object[] rows) => new
    {
        deliveryNoteNumber = deliveryNote,
        rows
    };

    /// <summary>One batch row; dates default to "made last month, expires in about 4 years".</summary>
    private static object Row(int lineId, string lot, int quantity, decimal unitCost, DateOnly? expiry = null) => new
    {
        purchaseOrderItemId = lineId,
        lotNumber = lot,
        manufactureDate = MadeLastMonth,
        expiryDate = expiry ?? ExpiresIn4Years,
        quantity,
        unitCost
    };

    private Task<HttpClient> SeededManagerAsync() => factory.GetAuthenticatedClientAsync(
        CustomWebApplicationFactory<Program>.ManagerEmail, CustomWebApplicationFactory<Program>.ManagerPassword);

    private Task<HttpClient> SeededPharmacistAsync() => factory.GetAuthenticatedClientAsync(
        CustomWebApplicationFactory<Program>.EmployeeEmail, CustomWebApplicationFactory<Program>.EmployeePassword);

    private static Task<(int OrderId, int LineA, int LineB)> CreateSentOrderAsync(
        HttpClient manager, int quantityA, int quantityB) => CreateOrderAsync(manager, quantityA, quantityB, send: true);

    /// <summary>
    /// A purchase order of the manager's pharmacy with two lines (two different active medications), optionally sent.
    /// Returns the order Id and the Ids of its two lines.
    /// </summary>
    private static async Task<(int OrderId, int LineA, int LineB)> CreateOrderAsync(
        HttpClient manager, int quantityA, int quantityB, bool send)
    {
        var supplierId = (await manager.GetFromJsonAsync<List<SupplierLookupQueryDto>>("api/suppliers/lookup"))!.First().Id;
        var medications = (await manager.GetFromJsonAsync<PageResultDto<ListMedicationsQueryDto>>(
            "api/medications?isActive=true&paging.pageSize=50"))!.Items;

        var create = await manager.PostAsJsonAsync(OrdersUrl, new
        {
            supplierId,
            expectedAt = Today.AddDays(7),
            note = (string?)null,
            items = new[]
            {
                new { medicationId = medications[0].Id, orderedQuantity = quantityA },
                new { medicationId = medications[1].Id, orderedQuantity = quantityB }
            }
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var orderId = (await create.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;

        if (send)
            Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsync($"{OrdersUrl}/{orderId}/send", null)).StatusCode);

        var order = await GetOrderAsync(manager, orderId);
        return (orderId,
            order.Items.Single(x => x.MedicationId == medications[0].Id).Id,
            order.Items.Single(x => x.MedicationId == medications[1].Id).Id);
    }

    private static async Task<GetPurchaseOrderByIdQueryDto> GetOrderAsync(HttpClient client, int id) =>
        (await client.GetFromJsonAsync<GetPurchaseOrderByIdQueryDto>($"{OrdersUrl}/{id}"))!;

    /// <summary>A new pharmacy and one new employee in it (manager or pharmacist), logged in.</summary>
    private async Task<(int PharmacyId, HttpClient Client)> NewPharmacyWithStaffAsync(HttpClient admin, UserRole role)
    {
        var pharmacy = await admin.PostAsJsonAsync("api/pharmacies", new
        {
            name = "Apoteka Prijem",
            code = $"R{Guid.NewGuid():N}"[..9].ToUpperInvariant(),
            address = "Titova 3",
            phone = "+387 33 111 444",
            cityId = 1
        });
        pharmacy.EnsureSuccessStatusCode();
        var pharmacyId = (await pharmacy.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;

        var email = $"g{Guid.NewGuid():N}@polica.local";
        var employee = await admin.PostAsJsonAsync("api/employees", new
        {
            firstname = "Test",
            lastname = "Prijem",
            email,
            role,
            pharmacyId,
            password = Password
        });
        employee.EnsureSuccessStatusCode();

        return (pharmacyId, await factory.GetAuthenticatedClientAsync(email, Password));
    }

    /// <summary>400 "validation.error" with exactly one field error, on <paramref name="field"/> (camelCase).</summary>
    private static async Task AssertSingleFieldErrorAsync(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorDto>();
        Assert.Equal(field, Assert.Single(error!.Errors!).Field);
    }
}
