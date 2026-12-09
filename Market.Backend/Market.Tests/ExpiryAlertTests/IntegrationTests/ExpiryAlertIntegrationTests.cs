using Market.Application.Modules.CodeLists.DosageForms.Queries.Lookup;
using Market.Application.Modules.CodeLists.Manufacturers.Queries.Lookup;
using Market.Application.Modules.ExpiryAlerts.Commands.Raise;
using Market.Application.Modules.ExpiryAlerts.Queries.List;
using Market.Application.Modules.ExpiryAlerts.Queries.UnacknowledgedCount;
using Market.Application.Modules.Settings.Common;
using Market.Domain.Entities.Identity;
using Market.Domain.Entities.Stock;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;

namespace Market.Tests.ExpiryAlertTests.IntegrationTests;

/// <summary>
/// Polica (#16): expiry alerts through the real HTTP pipeline on the InMemory test database: the job run (on demand,
/// through the administrator endpoint, exactly what the background job sends), the list, the badge count, acknowledging,
/// and the SoldOut resolution set by a dispense (#15).
/// </summary>
/// <remarks>
/// Acceptance criteria of #16 covered here: running the job twice creates no duplicates; changing thresholds in Settings
/// affects the next run and does not delete existing alerts; the badge count matches the unacknowledged alerts.
/// The background job itself is switched off in the tests (CustomWebApplicationFactory: ExpiryAlertJob:Enabled = false),
/// so alerts appear only when a test runs the job. A run covers the WHOLE shared test database, so every test checks only
/// the stock items it created itself (own pharmacy and medication, Guid names).
/// The issue's manual scenario is the seed of <see cref="JobRaisesCurrentLevels_AndSecondRunCreatesNoDuplicates"/>:
/// batches at +20, +60, +365 days and an expired one.
/// </remarks>
[Collection(IntegrationTestCollection.Name)]
public class ExpiryAlertIntegrationTests(CustomWebApplicationFactory<Program> factory)
{
    private const string AlertsUrl = "api/expiry-alerts";
    private const string Password = "Lozinka123";

    /// <summary>"Today" as the API sees it (the Sarajevo date, AppTimeProvider #5).</summary>
    private static DateOnly Today => DateOnly.FromDateTime(
        TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, "Europe/Sarajevo"));

    private sealed record CreatedResponse(int Id);
    private sealed record PageResultDto<T>(List<T> Items, int TotalItems);

    [Fact]
    public async Task JobRaisesCurrentLevels_AndSecondRunCreatesNoDuplicates()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var (pharmacyId, _) = await NewPharmacyWithStaffAsync(admin, UserRole.Pharmacist);
        var medicationId = await NewMedicationAsync(admin);

        // Default thresholds 90 / 30 (another test restores them if it changes them).
        var in20 = await SeedStockAsync(pharmacyId, medicationId, Today.AddDays(20), quantity: 5);
        var in60 = await SeedStockAsync(pharmacyId, medicationId, Today.AddDays(60), quantity: 5);
        var in365 = await SeedStockAsync(pharmacyId, medicationId, Today.AddDays(365), quantity: 5);
        var expired = await SeedStockAsync(pharmacyId, medicationId, Today.AddDays(-5), quantity: 5);
        var empty = await SeedStockAsync(pharmacyId, medicationId, Today.AddDays(10), quantity: 0);

        await RunJobAsync(admin);

        // Only the CURRENT level of each batch (no backfill: the +20 batch gets Second, not also First).
        Assert.Equal([ExpiryAlertLevel.Second], await LevelsAsync(in20));
        Assert.Equal([ExpiryAlertLevel.First], await LevelsAsync(in60));
        Assert.Equal([ExpiryAlertLevel.Expired], await LevelsAsync(expired));
        Assert.Empty(await LevelsAsync(in365)); // further than 90 days
        Assert.Empty(await LevelsAsync(empty)); // no packs: issue #16 "every StockItem with Quantity > 0"

        // Second run: nothing new for these stock items (acceptance criterion: no duplicates).
        await RunJobAsync(admin);
        Assert.Equal(3, await AlertCountForAsync(in20, in60, in365, expired, empty));
    }

    [Fact]
    public async Task ChangedThresholds_AffectTheNextRun_AndKeepExistingAlerts()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var (pharmacyId, _) = await NewPharmacyWithStaffAsync(admin, UserRole.Pharmacist);
        var medicationId = await NewMedicationAsync(admin);

        var in60 = await SeedStockAsync(pharmacyId, medicationId, Today.AddDays(60), quantity: 5);
        var in100 = await SeedStockAsync(pharmacyId, medicationId, Today.AddDays(100), quantity: 5);

        await RunJobAsync(admin);
        Assert.Equal([ExpiryAlertLevel.First], await LevelsAsync(in60));
        Assert.Empty(await LevelsAsync(in100)); // 100 > 90

        var original = (await admin.GetFromJsonAsync<AppSettingsDto>("api/settings"))!;
        try
        {
            // The administrator raises the first threshold to 120 and lowers the second to 50.
            await SaveThresholdsAsync(admin, original, first: 120, second: 50);
            await RunJobAsync(admin);

            // The +100 batch now has First (100 ≤ 120). The +60 batch is still First (60 > 50) and already has that alert,
            // so nothing new for it.
            Assert.Equal([ExpiryAlertLevel.First], await LevelsAsync(in100));
            Assert.Equal([ExpiryAlertLevel.First], await LevelsAsync(in60));

            // Back to strict thresholds (first 30, second 10): no level any more for either batch, yet the existing
            // alerts stay (the job only adds, never deletes).
            await SaveThresholdsAsync(admin, original, first: 30, second: 10);
            await RunJobAsync(admin);
            Assert.Equal([ExpiryAlertLevel.First], await LevelsAsync(in100));
            Assert.Equal([ExpiryAlertLevel.First], await LevelsAsync(in60));
        }
        finally
        {
            // Settings are shared by all tests: always put the original values back.
            await SaveThresholdsAsync(admin, original,
                original.ExpiryAlertFirstThresholdDays, original.ExpiryAlertSecondThresholdDays);
        }
    }

    [Fact]
    public async Task BadgeCount_MatchesUnacknowledgedList_AcknowledgeAndSoldOutLowerIt()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var (pharmacyId, pharmacist) = await NewPharmacyWithStaffAsync(admin, UserRole.Pharmacist);
        var (_, otherPharmacist) = await NewPharmacyWithStaffAsync(admin, UserRole.Pharmacist);
        var medicationId = await NewMedicationAsync(admin);

        await SeedStockAsync(pharmacyId, medicationId, Today.AddDays(60), quantity: 5);
        await SeedStockAsync(pharmacyId, medicationId, Today.AddDays(70), quantity: 5);
        var soon = await SeedStockAsync(pharmacyId, medicationId, Today.AddDays(20), quantity: 3);
        await RunJobAsync(admin);

        // 3 open, unacknowledged alerts in this pharmacy: the badge and the list (acknowledged=false) agree.
        Assert.Equal(3, await BadgeAsync(pharmacist));
        var unacknowledged = await ListAsync(pharmacist, "acknowledged=false");
        Assert.Equal(3, unacknowledged.TotalItems);
        Assert.Equal(Today.AddDays(20), unacknowledged.Items[0].ExpiryDate); // earliest expiry first

        // Another pharmacy's pharmacist sees none of them and cannot acknowledge them; the administrator only reads.
        Assert.Equal(0, (await ListAsync(otherPharmacist, "")).TotalItems);
        var firstId = unacknowledged.Items[0].Id;
        Assert.Equal(HttpStatusCode.Forbidden, (await otherPharmacist.PostAsync($"{AlertsUrl}/{firstId}/acknowledge", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsync($"{AlertsUrl}/{firstId}/acknowledge", null)).StatusCode);

        // Acknowledge one: the badge drops to 2, a second acknowledge of the same alert is a 409.
        var lastId = unacknowledged.Items[2].Id;
        Assert.Equal(HttpStatusCode.NoContent, (await pharmacist.PostAsync($"{AlertsUrl}/{lastId}/acknowledge", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await pharmacist.PostAsync($"{AlertsUrl}/{lastId}/acknowledge", null)).StatusCode);
        Assert.Equal(2, await BadgeAsync(pharmacist));
        Assert.Equal(2, (await ListAsync(pharmacist, "acknowledged=false")).TotalItems);

        // Dispense all 3 packs of the +20 batch (FEFO takes the earliest expiry first): its alert is resolved as SoldOut
        // in the same save (#15 route), so it leaves the badge and the default list.
        var dispense = await pharmacist.PostAsJsonAsync("api/dispenses", new
        {
            type = 2,
            prescriptionNumber = (string?)null,
            lines = new[] { new { medicationId, quantity = 3 } }
        });
        Assert.Equal(HttpStatusCode.Created, dispense.StatusCode);

        Assert.Equal(1, await BadgeAsync(pharmacist));
        Assert.DoesNotContain((await ListAsync(pharmacist, "")).Items, x => x.StockItemId == soon);

        var withResolved = await ListAsync(pharmacist, "includeResolved=true");
        Assert.Equal(ExpiryAlertResolution.SoldOut, withResolved.Items.Single(x => x.StockItemId == soon).Resolution);
    }

    [Fact]
    public async Task OnlyTheAdministratorRunsTheJob()
    {
        var pharmacist = await factory.GetAuthenticatedClientAsync(
            CustomWebApplicationFactory<Program>.EmployeeEmail, CustomWebApplicationFactory<Program>.EmployeePassword);

        Assert.Equal(HttpStatusCode.Forbidden, (await pharmacist.PostAsync($"{AlertsUrl}/run", null)).StatusCode);
    }

    // === Helpers ===

    private static async Task<RaiseExpiryAlertsResultDto> RunJobAsync(HttpClient admin)
    {
        var response = await admin.PostAsync($"{AlertsUrl}/run", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RaiseExpiryAlertsResultDto>())!;
    }

    private static async Task<int> BadgeAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<UnacknowledgedAlertCountDto>($"{AlertsUrl}/unacknowledged-count"))!.Count;

    private static async Task<PageResultDto<ListExpiryAlertsQueryDto>> ListAsync(HttpClient client, string query) =>
        (await client.GetFromJsonAsync<PageResultDto<ListExpiryAlertsQueryDto>>($"{AlertsUrl}?{query}&paging.pageSize=50"))!;

    private static async Task SaveThresholdsAsync(HttpClient admin, AppSettingsDto original, int first, int second)
    {
        var response = await admin.PutAsJsonAsync("api/settings", new
        {
            expiryAlertFirstThresholdDays = first,
            expiryAlertSecondThresholdDays = second,
            minShelfLifeOnReceiptDays = original.MinShelfLifeOnReceiptDays,
            transferSuggestionLookbackDays = original.TransferSuggestionLookbackDays
        });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    /// <summary>The levels of the alerts of one stock item, read from the database.</summary>
    private async Task<List<ExpiryAlertLevel>> LevelsAsync(int stockItemId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
        return await db.ExpiryAlerts.Where(x => x.StockItemId == stockItemId).OrderBy(x => x.Level).Select(x => x.Level).ToListAsync();
    }

    private async Task<int> AlertCountForAsync(params int[] stockItemIds)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
        return await db.ExpiryAlerts.CountAsync(x => stockItemIds.Contains(x.StockItemId));
    }

    /// <summary>Creates an active, over-the-counter medication through the API and returns its Id.</summary>
    private static async Task<int> NewMedicationAsync(HttpClient admin)
    {
        var name = "Upozorenje " + new string(Guid.NewGuid().ToString("N").Select(c => (char)('a' + c % 26)).Take(10).ToArray());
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

    /// <summary>
    /// One batch and its stock item straight into the test database (the Domain methods a goods receipt uses; a receipt
    /// cannot create a batch this close to expiry). Returns the stock item's Id; quantity 0 = an empty stock item.
    /// </summary>
    private async Task<int> SeedStockAsync(int pharmacyId, int medicationId, DateOnly expiry, int quantity)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();

        var batch = BatchEntity.Create(medicationId, $"E{Guid.NewGuid():N}"[..9], Today.AddDays(-400), expiry);
        var stock = StockItemEntity.Create(pharmacyId, batch);
        if (quantity > 0)
            stock.Receive(quantity, 2m);

        db.StockItems.Add(stock);
        await db.SaveChangesAsync();
        return stock.Id;
    }

    /// <summary>A new pharmacy and one new employee in it (manager or pharmacist), logged in.</summary>
    private async Task<(int PharmacyId, HttpClient Client)> NewPharmacyWithStaffAsync(HttpClient admin, UserRole role)
    {
        var pharmacy = await admin.PostAsJsonAsync("api/pharmacies", new
        {
            name = "Apoteka Upozorenja",
            code = $"U{Guid.NewGuid():N}"[..9].ToUpperInvariant(),
            address = "Titova 9",
            phone = "+387 33 111 777",
            cityId = 1
        });
        pharmacy.EnsureSuccessStatusCode();
        var pharmacyId = (await pharmacy.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;

        var email = $"u{Guid.NewGuid():N}@polica.local";
        var employee = await admin.PostAsJsonAsync("api/employees", new
        {
            firstname = "Test",
            lastname = "Upozorenja",
            email,
            role,
            pharmacyId,
            password = Password
        });
        employee.EnsureSuccessStatusCode();

        return (pharmacyId, await factory.GetAuthenticatedClientAsync(email, Password));
    }
}
