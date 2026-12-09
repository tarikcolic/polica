using Market.Application.Modules.CodeLists.DosageForms.Queries.Lookup;
using Market.Application.Modules.CodeLists.Manufacturers.Queries.Lookup;
using Market.Application.Modules.Settings.Common;
using Market.Application.Modules.Stock.Queries.TransferSuggestions;
using Market.Domain.Entities.Dispensing;
using Market.Domain.Entities.Identity;
using Market.Domain.Entities.Stock;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;

namespace Market.Tests.TransferSuggestionTests.IntegrationTests;

/// <summary>
/// Polica (#17): the transfer destination suggestion through the real HTTP pipeline on the InMemory test database
/// (GET api/stock/{id}/transfer-suggestions).
/// </summary>
/// <remarks>
/// Acceptance criteria of #17 covered here: the source and inactive pharmacies are excluded; the order matches the
/// dispensed quantities of the test data. (The third one, "single SQL query in the log", needs SQL Server: the InMemory
/// provider runs no SQL. It is checked manually and the SQL is pasted in the PR description.)
/// Dispenses are seeded straight into the database with the Domain methods (DispenseEntity.Create + AddItem), because
/// the API always stamps "now" on a dispense and these tests need dispenses from BEFORE the look-back period too.
/// The test database is shared by all test classes, so every test uses its own medication (Guid name): the suggestion
/// is per medication, so dispenses of other tests never mix in.
/// </remarks>
[Collection(IntegrationTestCollection.Name)]
public class TransferSuggestionIntegrationTests(CustomWebApplicationFactory<Program> factory)
{
    private const string Password = "Lozinka123";

    /// <summary>"Today" as the API sees it (the Sarajevo date, AppTimeProvider #5).</summary>
    private static DateOnly Today => DateOnly.FromDateTime(
        TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, "Europe/Sarajevo"));

    private sealed record CreatedResponse(int Id);

    [Fact]
    public async Task Suggestions_OrderedByConsumption_SourceInactiveAndOldDispensesExcluded()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var lookbackDays = await LookbackDaysAsync(admin);
        var medicationId = await NewMedicationAsync(admin);
        var recently = DateTime.UtcNow.AddDays(-1);
        var beforeThePeriod = DateTime.UtcNow.AddDays(-(lookbackDays + 5));

        // SOURCE: the critical batch (40 days left, 20 packs). The source itself sells the medication a lot (50 packs),
        // but it is where the batch already is, so it must not be suggested.
        var source = await NewPharmacyAsync(admin);
        var critical = await SeedStockAsync(source, medicationId, Today.AddDays(40), 20);
        await SeedDispenseAsync(await SeedStockAsync(source, medicationId, Today.AddDays(300), 60), 50, recently);

        // A: 12 packs in the period (two dispenses: 7 + 5) → 18 usable packs left. An expired batch (4 packs) is NOT
        // usable stock, and 100 packs sold BEFORE the period do not count as consumption.
        var a = await NewPharmacyAsync(admin);
        var aStock = await SeedStockAsync(a, medicationId, Today.AddDays(200), 30);
        await SeedDispenseAsync(aStock, 7, recently);
        await SeedDispenseAsync(aStock, 5, recently.AddDays(-3));
        await SeedStockAsync(a, medicationId, Today.AddDays(-3), 4);
        await SeedDispenseAsync(await SeedStockAsync(a, medicationId, Today.AddDays(250), 100), 100, beforeThePeriod);

        // B: 8 packs in the period → 2 packs left.
        var b = await NewPharmacyAsync(admin);
        await SeedDispenseAsync(await SeedStockAsync(b, medicationId, Today.AddDays(200), 10), 8, recently);

        // C: the most consumption of all (30 packs), but the pharmacy is INACTIVE → excluded.
        var c = await NewPharmacyAsync(admin);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"api/pharmacies/{c}/deactivate", null)).StatusCode);
        await SeedDispenseAsync(await SeedStockAsync(c, medicationId, Today.AddDays(200), 40), 30, recently);

        // D: has stock, but sold nothing in the period (only before it) → no consumption, no row.
        var d = await NewPharmacyAsync(admin);
        await SeedDispenseAsync(await SeedStockAsync(d, medicationId, Today.AddDays(200), 50), 20, beforeThePeriod);

        var result = await GetSuggestionsAsync(admin, critical);

        // The header describes the source batch.
        Assert.Equal(source, result.PharmacyId);
        Assert.Equal(medicationId, result.MedicationId);
        Assert.Equal(40, result.DaysUntilExpiry);
        Assert.Equal(20, result.Quantity);
        Assert.Equal(lookbackDays, result.LookbackDays);

        // Only A and B, highest consumption first: no source, no inactive C, no D without consumption in the period.
        Assert.Equal([a, b], result.Suggestions.Select(x => x.PharmacyId));

        var rowA = result.Suggestions[0];
        Assert.Equal(12, rowA.Consumption);
        Assert.Equal(18, rowA.CurrentStock); // 30 − 12; the expired 4 and the sold-out 100-pack batch add nothing
        Assert.Equal(12 * 40 / lookbackDays, rowA.EstimatedSellThrough); // 16 with the default 30 days

        var rowB = result.Suggestions[1];
        Assert.Equal(8, rowB.Consumption);
        Assert.Equal(2, rowB.CurrentStock);
        Assert.Equal(8 * 40 / lookbackDays, rowB.EstimatedSellThrough); // 10.67 → 10 with 30 days (rounded down)
    }

    [Fact]
    public async Task Suggestions_AtMostFive_HighestConsumptionFirst()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var medicationId = await NewMedicationAsync(admin);

        var source = await NewPharmacyAsync(admin);
        var critical = await SeedStockAsync(source, medicationId, Today.AddDays(30), 10);

        // Six pharmacies that sold 1, 2, … 6 packs; created in that order, so the expected order is the reverse.
        var pharmacies = new List<int>();
        for (var sold = 1; sold <= 6; sold++)
        {
            var pharmacyId = await NewPharmacyAsync(admin);
            await SeedDispenseAsync(await SeedStockAsync(pharmacyId, medicationId, Today.AddDays(200), 10), sold, DateTime.UtcNow.AddHours(-2));
            pharmacies.Add(pharmacyId);
        }

        var result = await GetSuggestionsAsync(admin, critical);

        // Top 5 by consumption: 6, 5, 4, 3, 2 packs; the pharmacy with 1 pack falls out.
        Assert.Equal(TransferSuggestionRules.MaxSuggestions, result.Suggestions.Count);
        Assert.Equal([6, 5, 4, 3, 2], result.Suggestions.Select(x => x.Consumption));
        Assert.Equal(Enumerable.Reverse(pharmacies).Take(5), result.Suggestions.Select(x => x.PharmacyId));
    }

    [Fact]
    public async Task NoDemandElsewhere_ReturnsEmptyList()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var medicationId = await NewMedicationAsync(admin);

        // Only the source sells the medication; another pharmacy merely holds it.
        var source = await NewPharmacyAsync(admin);
        var critical = await SeedStockAsync(source, medicationId, Today.AddDays(25), 10);
        await SeedDispenseAsync(critical, 3, DateTime.UtcNow.AddHours(-1));
        await SeedStockAsync(await NewPharmacyAsync(admin), medicationId, Today.AddDays(200), 15);

        var result = await GetSuggestionsAsync(admin, critical);

        Assert.Empty(result.Suggestions); // the panel shows "Nema potražnje u drugim apotekama"
        Assert.Equal(7, result.Quantity); // 10 − 3 dispensed
    }

    [Fact]
    public async Task ExpiredSourceBatch_ListsDemandWithZeroEstimate()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var medicationId = await NewMedicationAsync(admin);

        var source = await NewPharmacyAsync(admin);
        var expired = await SeedStockAsync(source, medicationId, Today.AddDays(-2), 6);
        var other = await NewPharmacyAsync(admin);
        await SeedDispenseAsync(await SeedStockAsync(other, medicationId, Today.AddDays(200), 30), 25, DateTime.UtcNow.AddDays(-1));

        var result = await GetSuggestionsAsync(admin, expired);

        // The demand is still shown, but an expired batch cannot be sold anywhere: the estimate is 0 (the panel says a
        // transfer is not possible, #18 refuses one).
        Assert.Equal(-2, result.DaysUntilExpiry);
        var row = Assert.Single(result.Suggestions);
        Assert.Equal(other, row.PharmacyId);
        Assert.Equal(25, row.Consumption);
        Assert.Equal(0, row.EstimatedSellThrough);
    }

    [Fact]
    public async Task OnlyTheSourceManagerAndTheAdministratorSeeSuggestions()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var medicationId = await NewMedicationAsync(admin);

        var source = await NewPharmacyAsync(admin);
        var critical = await SeedStockAsync(source, medicationId, Today.AddDays(20), 5);
        var sourceManager = await NewEmployeeAsync(admin, source, UserRole.Manager);
        var sourcePharmacist = await NewEmployeeAsync(admin, source, UserRole.Pharmacist);
        var otherManager = await NewEmployeeAsync(admin, await NewPharmacyAsync(admin), UserRole.Manager);

        var url = $"api/stock/{critical}/transfer-suggestions";

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await sourceManager.GetAsync(url)).StatusCode);

        // A pharmacist of the same pharmacy: the "AdminOrManager" policy; a manager elsewhere: the handler's check.
        Assert.Equal(HttpStatusCode.Forbidden, (await sourcePharmacist.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await otherManager.GetAsync(url)).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("api/stock/999999999/transfer-suggestions")).StatusCode);
    }

    // === Helpers ===

    private static async Task<GetTransferSuggestionsQueryDto> GetSuggestionsAsync(HttpClient client, int stockItemId)
    {
        var response = await client.GetAsync($"api/stock/{stockItemId}/transfer-suggestions");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<GetTransferSuggestionsQueryDto>())!;
    }

    /// <summary>TransferSuggestionLookbackDays as the API uses it (30 unless a test changed Settings).</summary>
    private static async Task<int> LookbackDaysAsync(HttpClient admin) =>
        (await admin.GetFromJsonAsync<AppSettingsDto>("api/settings"))!.TransferSuggestionLookbackDays;

    /// <summary>Creates an active, over-the-counter medication through the API and returns its Id.</summary>
    private static async Task<int> NewMedicationAsync(HttpClient admin)
    {
        var name = "Transfer " + new string(Guid.NewGuid().ToString("N").Select(c => (char)('a' + c % 26)).Take(10).ToArray());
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

    /// <summary>A new active pharmacy through the API (unique code); returns its Id.</summary>
    private static async Task<int> NewPharmacyAsync(HttpClient admin)
    {
        var response = await admin.PostAsJsonAsync("api/pharmacies", new
        {
            name = "Apoteka Transfer",
            code = $"T{Guid.NewGuid():N}"[..9].ToUpperInvariant(),
            address = "Titova 17",
            phone = "+387 33 111 717",
            cityId = 1
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;
    }

    /// <summary>A new employee (manager or pharmacist) of the pharmacy, logged in.</summary>
    private async Task<HttpClient> NewEmployeeAsync(HttpClient admin, int pharmacyId, UserRole role)
    {
        var email = $"t{Guid.NewGuid():N}@polica.local";
        var response = await admin.PostAsJsonAsync("api/employees", new
        {
            firstname = "Test",
            lastname = "Transfer",
            email,
            role,
            pharmacyId,
            password = Password
        });
        response.EnsureSuccessStatusCode();
        return await factory.GetAuthenticatedClientAsync(email, Password);
    }

    /// <summary>
    /// One batch and its stock item straight into the test database (the Domain methods a goods receipt uses; a receipt
    /// cannot create a batch this close to expiry). Returns the stock item's Id.
    /// </summary>
    private async Task<int> SeedStockAsync(int pharmacyId, int medicationId, DateOnly expiry, int quantity)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();

        var batch = BatchEntity.Create(medicationId, $"T{Guid.NewGuid():N}"[..9], Today.AddDays(-400), expiry);
        var stock = StockItemEntity.Create(pharmacyId, batch);
        stock.Receive(quantity, 2m);

        db.StockItems.Add(stock);
        await db.SaveChangesAsync();
        return stock.Id;
    }

    /// <summary>
    /// A dispense of <paramref name="quantity"/> packs from one stock item at a chosen moment (UTC), with the same Domain
    /// methods the dispense handler uses (Create + AddItem, which also decrements the stock item). No StockMovement: the
    /// suggestion reads only Dispenses and DispenseItems.
    /// </summary>
    private async Task SeedDispenseAsync(int stockItemId, int quantity, DateTime dispensedAtUtc)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();

        var stock = await db.StockItems.SingleAsync(x => x.Id == stockItemId);
        // Any existing user as the pharmacist: the suggestion does not look at who dispensed.
        var pharmacistId = await db.Users.Select(x => x.Id).FirstAsync();

        var dispense = DispenseEntity.Create(
            $"DSP-T-{Guid.NewGuid():N}"[..20], DispenseType.OverTheCounter, null, stock.PharmacyId, pharmacistId, dispensedAtUtc);
        dispense.AddItem(stock, quantity);

        db.Dispenses.Add(dispense);
        await db.SaveChangesAsync();
    }
}
