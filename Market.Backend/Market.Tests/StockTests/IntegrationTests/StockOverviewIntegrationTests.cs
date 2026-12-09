using Market.Application.Modules.CodeLists.DosageForms.Queries.Lookup;
using Market.Application.Modules.CodeLists.Manufacturers.Queries.Lookup;
using Market.Application.Modules.Settings.Common;
using Market.Application.Modules.Stock.Queries.List;
using Market.Application.Modules.Stock.Queries.LowStock;
using Market.Domain.Entities.Identity;
using Market.Domain.Entities.Stock;
using Market.Shared.Dtos;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;

namespace Market.Tests.StockTests.IntegrationTests;

/// <summary>
/// Polica (#14): the stock overview through the real HTTP pipeline (routing, JWT, policies, validators, handlers,
/// MarketExceptionHandler) on the InMemory test database.
/// </summary>
/// <remarks>
/// Covers the acceptance criteria of #14: scoped to the user's pharmacy and the administrator can filter by pharmacy;
/// days left and the alert level follow the thresholds from Settings (and the level filter returns the same rows);
/// the low stock list; the shelf location edit and who may do it.
/// Stock is written straight into the test database (Batch.Create, StockItem.Create/Receive), because a goods receipt
/// (#13) cannot create the batches these tests need: an expired one or one inside the alert thresholds is rejected by
/// the minimum shelf life. Every test makes its own pharmacies and medications (Guid names), because all tests share
/// one database; every query searches by the test's own medication name, so seeded data never gets in the way.
/// </remarks>
[Collection(IntegrationTestCollection.Name)]
public class StockOverviewIntegrationTests(CustomWebApplicationFactory<Program> factory)
{
    private const string StockUrl = "api/stock";
    private const string Password = "Lozinka123";

    /// <summary>
    /// "Today" exactly as the API sees it: the date in Sarajevo (AppTimeProvider, #5), not the UTC date, so the boundary
    /// checks below also pass between 00:00 and 01:00 Sarajevo time.
    /// </summary>
    private static DateOnly Today => DateOnly.FromDateTime(
        TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, "Europe/Sarajevo"));

    private sealed record CreatedResponse(int Id);
    private sealed record PageResultDto<T>(List<T> Items, int TotalItems);

    // === Scoping ===

    [Fact]
    public async Task Pharmacist_SeesOnlyOwnPharmacy_AndZeroQuantityOnlyOnRequest()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var (pharmacyA, pharmacistA) = await NewPharmacyWithStaffAsync(admin, UserRole.Pharmacist);
        var (pharmacyB, _) = await NewPharmacyWithStaffAsync(admin, UserRole.Pharmacist);
        var (medicationId, name) = await NewMedicationAsync(admin, minStockLevel: 0);

        var lotA = await SeedStockAsync(pharmacyA, medicationId, Today.AddDays(400), quantity: 5, unitCost: 2.50m);
        var lotEmpty = await SeedStockAsync(pharmacyA, medicationId, Today.AddDays(500), quantity: 0);
        var lotB = await SeedStockAsync(pharmacyB, medicationId, Today.AddDays(400), quantity: 7, unitCost: 1m);

        // The pharmacist asks for pharmacy B in the URL: ignored, always the own pharmacy (issue #14 scoping).
        // The empty stock item is hidden by default ("include zero quantity" is off).
        var own = await ListAsync(pharmacistA, $"search={name}&pharmacyId={pharmacyB}");
        var row = Assert.Single(own.Items);
        Assert.Equal(lotA, row.LotNumber);
        Assert.Equal(pharmacyA, row.PharmacyId);
        Assert.Equal(5, row.Quantity);
        Assert.Equal(12.50m, row.Value); // 5 × 2.50, computed by the query

        var withZero = await ListAsync(pharmacistA, $"search={name}&includeZeroQuantity=true");
        Assert.Equal([lotA, lotEmpty], withZero.Items.Select(x => x.LotNumber)); // default sort: expiry ascending

        // The administrator sees the whole chain, and one pharmacy when it is chosen in the filter.
        var chain = await ListAsync(admin, $"search={name}");
        Assert.Equal([pharmacyA, pharmacyB], chain.Items.Select(x => x.PharmacyId).Order());

        var onlyB = await ListAsync(admin, $"search={name}&pharmacyId={pharmacyB}");
        Assert.Equal(lotB, Assert.Single(onlyB.Items).LotNumber);
    }

    // === Days left and alert level ===

    [Fact]
    public async Task DaysLeftAndAlertLevel_FollowSettings_AndTheLevelFilterReturnsTheSameRows()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var (pharmacyId, pharmacist) = await NewPharmacyWithStaffAsync(admin, UserRole.Pharmacist);
        var (medicationId, name) = await NewMedicationAsync(admin, minStockLevel: 0);

        // The thresholds in Settings right now (the defaults 90 / 30 unless a test changed them; SettingsIntegrationTests
        // restores them in a finally block).
        var settings = (await admin.GetFromJsonAsync<AppSettingsDto>("api/settings"))!;
        var first = settings.ExpiryAlertFirstThresholdDays;
        var second = settings.ExpiryAlertSecondThresholdDays;

        // One batch per level, right on the boundaries: exactly the second threshold, exactly the first, one day beyond.
        var expired = await SeedStockAsync(pharmacyId, medicationId, Today.AddDays(-5), quantity: 1);
        var secondLot = await SeedStockAsync(pharmacyId, medicationId, Today.AddDays(second), quantity: 1);
        var firstLot = await SeedStockAsync(pharmacyId, medicationId, Today.AddDays(first), quantity: 1);
        var noAlert = await SeedStockAsync(pharmacyId, medicationId, Today.AddDays(first + 1), quantity: 1);

        // Default sort (expiry ascending): the most urgent batch first.
        var all = (await ListAsync(pharmacist, $"search={name}")).Items;
        Assert.Equal([expired, secondLot, firstLot, noAlert], all.Select(x => x.LotNumber));
        Assert.Equal([-5, second, first, first + 1], all.Select(x => x.DaysLeft));
        Assert.Equal(
            [ExpiryAlertLevel.Expired, ExpiryAlertLevel.Second, ExpiryAlertLevel.First, null],
            all.Select(x => x.AlertLevel));

        // The filter (expiry date ranges in SQL) returns exactly the rows that have that level (badge, in memory).
        Assert.Equal(expired, Assert.Single((await ListAsync(pharmacist, $"search={name}&alertLevel=3")).Items).LotNumber);
        Assert.Equal(secondLot, Assert.Single((await ListAsync(pharmacist, $"search={name}&alertLevel=2")).Items).LotNumber);
        Assert.Equal(firstLot, Assert.Single((await ListAsync(pharmacist, $"search={name}&alertLevel=First")).Items).LotNumber);

        // "Expiry before date" is inclusive: up to the first threshold day = the first three batches.
        var upTo = await ListAsync(pharmacist, $"search={name}&expiryTo={Today.AddDays(first):yyyy-MM-dd}");
        Assert.Equal(3, upTo.TotalItems);

        // Sorted by expiry descending: the batch without an alert comes first.
        var desc = await ListAsync(pharmacist, $"search={name}&sortBy=ExpiryDate&sortDescending=true");
        Assert.Equal(noAlert, desc.Items[0].LotNumber);

        // An alert level that does not exist is a 400 (ListStockQueryValidator), not a 500.
        var bad = await pharmacist.GetAsync($"{StockUrl}?alertLevel=9");
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
    }

    // === Low stock ===

    [Fact]
    public async Task LowStock_CountsOnlyUsablePacks_AndListsMedicationsWithNoStockAtAll()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var (pharmacyId, pharmacist) = await NewPharmacyWithStaffAsync(admin, UserRole.Pharmacist);

        // One shared name prefix, so one search finds exactly this test's medications.
        var prefix = UniqueName();
        var (none, _) = await NewMedicationAsync(admin, minStockLevel: 10, name: prefix + " a");
        var (fewUsable, _) = await NewMedicationAsync(admin, minStockLevel: 10, name: prefix + " b");
        var (enough, _) = await NewMedicationAsync(admin, minStockLevel: 10, name: prefix + " c");
        var (noMinimum, _) = await NewMedicationAsync(admin, minStockLevel: 0, name: prefix + " d");

        // "none": not a single pack in this pharmacy → available 0.
        // "fewUsable": 4 usable packs + 20 EXPIRED ones → only the 4 count.
        await SeedStockAsync(pharmacyId, fewUsable, Today.AddDays(300), quantity: 4);
        await SeedStockAsync(pharmacyId, fewUsable, Today.AddDays(-1), quantity: 20);
        // "enough": 15 ≥ 10 → not listed. "noMinimum": minimum 0 → never listed.
        await SeedStockAsync(pharmacyId, enough, Today.AddDays(300), quantity: 15);

        var rows = (await pharmacist.GetFromJsonAsync<PageResultDto<ListLowStockQueryDto>>(
            $"{StockUrl}/low-stock?search={Uri.EscapeDataString(prefix)}&paging.pageSize=50"))!.Items;

        // Biggest shortage first: "none" misses 10, "fewUsable" misses 6.
        Assert.Equal([none, fewUsable], rows.Select(x => x.MedicationId));
        Assert.Equal([0, 4], rows.Select(x => x.AvailableQuantity));
        Assert.Equal([10, 6], rows.Select(x => x.Shortage));
        Assert.All(rows, x => Assert.Equal(pharmacyId, x.PharmacyId));
        Assert.DoesNotContain(rows, x => x.MedicationId == enough || x.MedicationId == noMinimum);

        // The administrator without a pharmacy filter: one row per (active pharmacy, medication), so the same two
        // medications appear for this pharmacy AND for the others (they have none of them either).
        var chain = (await admin.GetFromJsonAsync<PageResultDto<ListLowStockQueryDto>>(
            $"{StockUrl}/low-stock?search={Uri.EscapeDataString(prefix)}&paging.pageSize=1000"))!.Items;
        Assert.True(chain.Count > 2);
        Assert.Equal(2, chain.Count(x => x.PharmacyId == pharmacyId));
    }

    // === Shelf location ===

    [Fact]
    public async Task ShelfLocation_OwnPharmacyOnly_AdministratorForbidden_TooLongRejected()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var (pharmacyId, pharmacist) = await NewPharmacyWithStaffAsync(admin, UserRole.Pharmacist);
        var (_, otherPharmacist) = await NewPharmacyWithStaffAsync(admin, UserRole.Pharmacist);
        var (medicationId, name) = await NewMedicationAsync(admin, minStockLevel: 0);
        await SeedStockAsync(pharmacyId, medicationId, Today.AddDays(400), quantity: 3);
        var stockItemId = Assert.Single((await ListAsync(pharmacist, $"search={name}")).Items).Id;

        // Own pharmacy: 204, stored trimmed.
        var ok = await pharmacist.PutAsJsonAsync(ShelfUrl(stockItemId), new { shelfLocation = "  Regal B3 " });
        Assert.Equal(HttpStatusCode.NoContent, ok.StatusCode);
        Assert.Equal("Regal B3", Assert.Single((await ListAsync(pharmacist, $"search={name}")).Items).ShelfLocation);

        // Another pharmacy's pharmacist: 403 from the handler. The administrator: 403 from the "PharmacyStaff" policy.
        var body = new { shelfLocation = "Regal X" };
        Assert.Equal(HttpStatusCode.Forbidden, (await otherPharmacist.PutAsJsonAsync(ShelfUrl(stockItemId), body)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PutAsJsonAsync(ShelfUrl(stockItemId), body)).StatusCode);

        // Too long: 400 on the "shelfLocation" field (validator). Unknown stock item: 404.
        var tooLong = await pharmacist.PutAsJsonAsync(ShelfUrl(stockItemId), new { shelfLocation = new string('x', 51) });
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        var error = await tooLong.Content.ReadFromJsonAsync<ErrorDto>();
        Assert.Equal("shelfLocation", Assert.Single(error!.Errors!).Field);

        Assert.Equal(HttpStatusCode.NotFound, (await pharmacist.PutAsJsonAsync(ShelfUrl(999_999), body)).StatusCode);

        // An empty text clears the location again.
        await pharmacist.PutAsJsonAsync(ShelfUrl(stockItemId), new { shelfLocation = "" });
        Assert.Null(Assert.Single((await ListAsync(pharmacist, $"search={name}")).Items).ShelfLocation);
    }

    // === Helpers ===

    private static string ShelfUrl(int stockItemId) => $"{StockUrl}/{stockItemId}/shelf-location";

    private static async Task<PageResultDto<ListStockQueryDto>> ListAsync(HttpClient client, string query) =>
        (await client.GetFromJsonAsync<PageResultDto<ListStockQueryDto>>($"{StockUrl}?{query}&paging.pageSize=50"))!;

    /// <summary>A medication name no other test uses, letters only (e.g. "Zaliha kqzmbtaewd").</summary>
    private static string UniqueName() => "Zaliha " + new string(Guid.NewGuid().ToString("N")
        .Select(c => (char)('a' + c % 26)).Take(10).ToArray());

    /// <summary>Creates an active medication through the API (administrator) and returns its Id and name.</summary>
    private static async Task<(int Id, string Name)> NewMedicationAsync(HttpClient admin, int minStockLevel, string? name = null)
    {
        name ??= UniqueName();
        var manufacturerId = (await admin.GetFromJsonAsync<List<ManufacturerLookupQueryDto>>("api/manufacturers/lookup"))!
            .First().Id;
        var dosageFormId = (await admin.GetFromJsonAsync<List<DosageFormLookupQueryDto>>("api/dosage-forms/lookup"))!
            .First().Id;

        var response = await admin.PostAsJsonAsync("api/medications", new
        {
            name,
            atcCode = "N02BE01",
            strength = "500 mg",
            packSize = 20,
            isPrescriptionOnly = false,
            minStockLevel,
            manufacturerId,
            dosageFormId
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return ((await response.Content.ReadFromJsonAsync<CreatedResponse>())!.Id, name);
    }

    /// <summary>
    /// Writes one batch and its stock item in a pharmacy straight into the test database and returns the lot number.
    /// Uses the same Domain methods as the goods receipt (Batch.Create, StockItem.Create, Receive), so the data is what
    /// the application itself would store; quantity 0 = an empty stock item (nothing received).
    /// </summary>
    private async Task<string> SeedStockAsync(
        int pharmacyId, int medicationId, DateOnly expiry, int quantity, decimal unitCost = 2m)
    {
        var lot = $"S{Guid.NewGuid():N}"[..9].ToUpperInvariant();

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();

        var batch = BatchEntity.Create(medicationId, lot, Today.AddDays(-400), expiry);
        var stock = StockItemEntity.Create(pharmacyId, batch);
        if (quantity > 0)
            stock.Receive(quantity, unitCost);

        db.StockItems.Add(stock); // the new batch is saved with it (navigation)
        await db.SaveChangesAsync();
        return lot;
    }

    /// <summary>A new pharmacy and one new employee in it (manager or pharmacist), logged in.</summary>
    private async Task<(int PharmacyId, HttpClient Client)> NewPharmacyWithStaffAsync(HttpClient admin, UserRole role)
    {
        var pharmacy = await admin.PostAsJsonAsync("api/pharmacies", new
        {
            name = "Apoteka Zalihe",
            code = $"Z{Guid.NewGuid():N}"[..9].ToUpperInvariant(),
            address = "Titova 5",
            phone = "+387 33 111 555",
            cityId = 1
        });
        pharmacy.EnsureSuccessStatusCode();
        var pharmacyId = (await pharmacy.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;

        var email = $"z{Guid.NewGuid():N}@polica.local";
        var employee = await admin.PostAsJsonAsync("api/employees", new
        {
            firstname = "Test",
            lastname = "Zalihe",
            email,
            role,
            pharmacyId,
            password = Password
        });
        employee.EnsureSuccessStatusCode();

        return (pharmacyId, await factory.GetAuthenticatedClientAsync(email, Password));
    }
}
