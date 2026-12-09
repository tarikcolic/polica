using Market.Application.Modules.CodeLists.DosageForms.Queries.Lookup;
using Market.Application.Modules.CodeLists.Manufacturers.Queries.Lookup;
using Market.Application.Modules.Dispensing.Queries.DispensableMedications;
using Market.Application.Modules.Dispensing.Queries.GetById;
using Market.Application.Modules.Dispensing.Queries.List;
using Market.Application.Modules.Dispensing.Queries.Preview;
using Market.Domain.Entities.Dispensing;
using Market.Domain.Entities.Identity;
using Market.Domain.Entities.Stock;
using Market.Shared.Dtos;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;

namespace Market.Tests.DispenseTests.IntegrationTests;

/// <summary>
/// Polica (#15): FEFO dispensing through the real HTTP pipeline (routing, JWT, the "PharmacyStaff" policy, validators,
/// handlers, entity methods, MarketExceptionHandler) on the InMemory test database.
/// </summary>
/// <remarks>
/// Covers the acceptance criteria of #15 end to end: a request spanning two batches takes the earlier expiry first;
/// expired and recalled batches are never allocated (nor shown as available); insufficient stock rejects the whole
/// dispense and nothing is saved; the prescription rules; plus who may dispense and who sees which history.
/// The allocator's own cases (tie-break by lot, boundaries) are in FefoAllocatorUnitTests.
///
/// Not covered here: the concurrent dispense (409). The InMemory provider does not generate SQL Server rowversion values,
/// so it cannot reproduce two requests racing on the same RowVersion; that check is manual on SQL Server (issue #15:
/// "two browser sessions, same batch, submit together").
///
/// Stock is written straight into the test database with the Domain methods (Batch.Create, StockItem.Create/Receive), as
/// in StockOverviewIntegrationTests: a goods receipt cannot create an expired batch. Every test makes its own pharmacy
/// and medications (Guid names), because all tests share one database.
/// </remarks>
[Collection(IntegrationTestCollection.Name)]
public class DispenseIntegrationTests(CustomWebApplicationFactory<Program> factory)
{
    private const string DispensesUrl = "api/dispenses";
    private const string Password = "Lozinka123";

    /// <summary>"Today" as the API sees it (the Sarajevo date, AppTimeProvider #5), not the UTC date.</summary>
    private static DateOnly Today => DateOnly.FromDateTime(
        TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, "Europe/Sarajevo"));

    private sealed record CreatedResponse(int Id);
    private sealed record PageResultDto<T>(List<T> Items, int TotalItems);

    // === The FEFO flow ===

    [Fact]
    public async Task SpanningTwoLots_TakesEarlierExpiryFirst_SkipsExpiredAndRecalled_WritesRowsAndMovements()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var (pharmacyId, pharmacist) = await NewPharmacyWithStaffAsync(admin, UserRole.Pharmacist);
        var (medicationId, name) = await NewMedicationAsync(admin, prescriptionOnly: false);

        // Four batches of the same medication in this pharmacy. Only EARLY (2) and LATE (10) are usable; the expired and
        // the recalled one expire EARLIER, so a sort by expiry alone would wrongly start with them.
        var late = await SeedStockAsync(pharmacyId, medicationId, Today.AddDays(300), quantity: 10, unitCost: 3m);
        var early = await SeedStockAsync(pharmacyId, medicationId, Today.AddDays(60), quantity: 2, unitCost: 2m);
        var expired = await SeedStockAsync(pharmacyId, medicationId, Today.AddDays(-5), quantity: 20);
        var recalled = await SeedStockAsync(pharmacyId, medicationId, Today.AddDays(30), quantity: 20, recalled: true);

        // 1) Autocomplete: only the usable packs are "available" (2 + 10, not the 40 unusable ones).
        var options = await pharmacist.GetFromJsonAsync<List<DispensableMedicationDto>>(
            $"{DispensesUrl}/medications?q={name}");
        Assert.Equal(12, Assert.Single(options!).AvailableQuantity);

        // 2) Preview of 5 packs: all 2 of EARLY, then 3 of LATE. Nothing is saved by a preview.
        var preview = await PreviewAsync(pharmacist, Line(medicationId, 5));
        Assert.True(preview.AllCovered);
        var previewLine = Assert.Single(preview.Lines);
        Assert.Equal(12, previewLine.AvailableQuantity);
        Assert.Equal(new[] { (early.Lot, 2), (late.Lot, 3) },
            previewLine.Allocations.Select(x => (x.LotNumber, x.Quantity)));
        Assert.Equal(2, await QuantityAsync(early.StockItemId)); // unchanged after the preview

        // 3) The real dispense: the same allocation, saved.
        var response = await pharmacist.PostAsJsonAsync(DispensesUrl, Body(DispenseType.OverTheCounter, null,
            Line(medicationId, 5)));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var dispenseId = (await response.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;

        Assert.Equal(0, await QuantityAsync(early.StockItemId));
        Assert.Equal(7, await QuantityAsync(late.StockItemId));
        Assert.Equal(20, await QuantityAsync(expired.StockItemId)); // never touched
        Assert.Equal(20, await QuantityAsync(recalled.StockItemId)); // never touched

        // One row per batch used, with the cost snapshot, and one Dispense movement per row (negative, linked to it).
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
            var items = await db.DispenseItems.Where(x => x.DispenseId == dispenseId).ToListAsync();
            Assert.Equal(2, items.Count);
            Assert.Equal(2m, items.Single(x => x.StockItemId == early.StockItemId).UnitCostSnapshot);
            Assert.Equal(3m, items.Single(x => x.StockItemId == late.StockItemId).UnitCostSnapshot);

            var itemIds = items.Select(x => x.Id).ToList();
            var movements = await db.StockMovements
                .Where(x => x.DispenseItemId != null && itemIds.Contains(x.DispenseItemId.Value))
                .ToListAsync();
            Assert.Equal(2, movements.Count);
            Assert.All(movements, x => Assert.Equal(StockMovementType.Dispense, x.Type));
            Assert.Equal(-5, movements.Sum(x => x.QuantityChange));
        }

        // 4) Detail: the lots that were used and the cost of goods (2·2 + 3·3 = 13 KM).
        var detail = await pharmacist.GetFromJsonAsync<GetDispenseByIdQueryDto>($"{DispensesUrl}/{dispenseId}");
        Assert.StartsWith($"DSP-{Today.Year}-", detail!.Number);
        Assert.Equal(13m, detail.TotalCost);
        Assert.Equal(new[] { early.Lot, late.Lot }, detail.Items.Select(x => x.LotNumber)); // earliest expiry first

        // 5) The autocomplete now shows the rest: 7 packs (only LATE is left).
        options = await pharmacist.GetFromJsonAsync<List<DispensableMedicationDto>>($"{DispensesUrl}/medications?q={name}");
        Assert.Equal(7, Assert.Single(options!).AvailableQuantity);
    }

    [Fact]
    public async Task InsufficientStock_RejectsWholeDispense_NothingSaved()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var (pharmacyId, pharmacist) = await NewPharmacyWithStaffAsync(admin, UserRole.Pharmacist);
        var (enoughId, _) = await NewMedicationAsync(admin, prescriptionOnly: false);
        var (shortId, _) = await NewMedicationAsync(admin, prescriptionOnly: false);

        var enough = await SeedStockAsync(pharmacyId, enoughId, Today.AddDays(200), quantity: 10);
        var shortStock = await SeedStockAsync(pharmacyId, shortId, Today.AddDays(200), quantity: 3);
        await SeedStockAsync(pharmacyId, shortId, Today.AddDays(-1), quantity: 50); // expired: does not count

        // Line 0 could be covered, line 1 cannot (3 usable < 4) → the WHOLE dispense is rejected.
        var response = await pharmacist.PostAsJsonAsync(DispensesUrl, Body(DispenseType.OverTheCounter, null,
            Line(enoughId, 2), Line(shortId, 4)));

        await AssertSingleFieldErrorAsync(response, "lines[1].quantity");
        Assert.Equal(10, await QuantityAsync(enough.StockItemId)); // line 0 was NOT dispensed partially
        Assert.Equal(3, await QuantityAsync(shortStock.StockItemId));

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
        Assert.False(await db.Dispenses.AnyAsync(x => x.PharmacyId == pharmacyId));

        // The preview reports the same line as not covered (200, so the dialog can show it), and allocates nothing.
        var preview = await PreviewAsync(pharmacist, Line(enoughId, 2), Line(shortId, 4));
        Assert.False(preview.AllCovered);
        Assert.False(preview.Lines[1].IsCovered);
        Assert.Equal(3, preview.Lines[1].AvailableQuantity);
        Assert.Empty(preview.Lines[1].Allocations);
    }

    // === Prescription rules ===

    [Fact]
    public async Task PrescriptionRules_EnforcedByTheApi()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var (pharmacyId, pharmacist) = await NewPharmacyWithStaffAsync(admin, UserRole.Pharmacist);
        var (rxId, _) = await NewMedicationAsync(admin, prescriptionOnly: true);
        var rxStock = await SeedStockAsync(pharmacyId, rxId, Today.AddDays(200), quantity: 5);

        // A prescription-only medication over the counter → 400 on that line.
        await AssertSingleFieldErrorAsync(
            await pharmacist.PostAsJsonAsync(DispensesUrl, Body(DispenseType.OverTheCounter, null, Line(rxId, 1))),
            "lines[0].medicationId");

        // Type Prescription without a prescription number → 400 on the number (validator).
        await AssertSingleFieldErrorAsync(
            await pharmacist.PostAsJsonAsync(DispensesUrl, Body(DispenseType.Prescription, "  ", Line(rxId, 1))),
            "prescriptionNumber");

        Assert.Equal(5, await QuantityAsync(rxStock.StockItemId)); // neither attempt changed the stock

        // On prescription with a number → 201, the number is stored (trimmed).
        var ok = await pharmacist.PostAsJsonAsync(DispensesUrl, Body(DispenseType.Prescription, " RP-55821 ", Line(rxId, 1)));
        Assert.Equal(HttpStatusCode.Created, ok.StatusCode);
        var id = (await ok.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;

        var detail = await pharmacist.GetFromJsonAsync<GetDispenseByIdQueryDto>($"{DispensesUrl}/{id}");
        Assert.Equal(DispenseType.Prescription, detail!.Type);
        Assert.Equal("RP-55821", detail.PrescriptionNumber);
        Assert.Equal(4, await QuantityAsync(rxStock.StockItemId));
    }

    // === Who may do what ===

    [Fact]
    public async Task OnlyPharmacyStaffDispense_AndHistoryIsScopedToOwnPharmacy()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var (pharmacyA, managerA) = await NewPharmacyWithStaffAsync(admin, UserRole.Manager);
        var (_, pharmacistB) = await NewPharmacyWithStaffAsync(admin, UserRole.Pharmacist);
        var (medicationId, name) = await NewMedicationAsync(admin, prescriptionOnly: false);
        await SeedStockAsync(pharmacyA, medicationId, Today.AddDays(200), quantity: 5);

        // The administrator has no pharmacy: no dispensing, no autocomplete, no preview ("PharmacyStaff" policy).
        var body = Body(DispenseType.OverTheCounter, null, Line(medicationId, 1));
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsJsonAsync(DispensesUrl, body)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync($"{DispensesUrl}/medications?q={name}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await admin.PostAsJsonAsync($"{DispensesUrl}/preview", new { lines = new[] { Line(medicationId, 1) } })).StatusCode);

        // The MANAGER of pharmacy A may dispense too (issue #15: "pharmacist or manager of the pharmacy").
        var created = await managerA.PostAsJsonAsync(DispensesUrl, body);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;

        // Pharmacist of B: A's stock is not offered, A's dispense is 403, and A's history is not in B's list, even with
        // pharmacyId=A in the URL (ignored for staff).
        Assert.Empty((await pharmacistB.GetFromJsonAsync<List<DispensableMedicationDto>>(
            $"{DispensesUrl}/medications?q={name}"))!);
        Assert.Equal(HttpStatusCode.Forbidden, (await pharmacistB.GetAsync($"{DispensesUrl}/{id}")).StatusCode);
        var listB = await pharmacistB.GetFromJsonAsync<PageResultDto<ListDispensesQueryDto>>(
            $"{DispensesUrl}?pharmacyId={pharmacyA}&paging.pageSize=100");
        Assert.DoesNotContain(listB!.Items, x => x.Id == id);

        // The administrator reads the whole chain and can filter by pharmacy and date.
        var listAdmin = await admin.GetFromJsonAsync<PageResultDto<ListDispensesQueryDto>>(
            $"{DispensesUrl}?pharmacyId={pharmacyA}&dispensedFrom={Today:yyyy-MM-dd}&dispensedTo={Today:yyyy-MM-dd}");
        var row = Assert.Single(listAdmin!.Items);
        Assert.Equal(id, row.Id);
        Assert.Equal(1, row.MedicationCount);
        Assert.Equal(1, row.TotalQuantity);

        // A date range in the future is empty; a range that ends before it starts is a 400.
        var tomorrow = Today.AddDays(1).ToString("yyyy-MM-dd");
        Assert.Empty((await admin.GetFromJsonAsync<PageResultDto<ListDispensesQueryDto>>(
            $"{DispensesUrl}?pharmacyId={pharmacyA}&dispensedFrom={tomorrow}"))!.Items);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync(
            $"{DispensesUrl}?dispensedFrom={tomorrow}&dispensedTo={Today:yyyy-MM-dd}")).StatusCode);
    }

    [Fact]
    public async Task SameMedicationTwice_IsRejectedByTheValidator()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var (_, pharmacist) = await NewPharmacyWithStaffAsync(admin, UserRole.Pharmacist);
        var (medicationId, _) = await NewMedicationAsync(admin, prescriptionOnly: false);

        // Two lines of one medication would each "see" all its packs; one line per medication is required.
        await AssertSingleFieldErrorAsync(
            await pharmacist.PostAsJsonAsync(DispensesUrl, Body(DispenseType.OverTheCounter, null,
                Line(medicationId, 1), Line(medicationId, 1))),
            "lines[1].medicationId");
    }

    // === Helpers ===

    private static object Line(int medicationId, int quantity) => new { medicationId, quantity };

    private static object Body(DispenseType type, string? prescriptionNumber, params object[] lines) => new
    {
        type,
        prescriptionNumber,
        lines
    };

    private static async Task<PreviewDispenseQueryDto> PreviewAsync(HttpClient client, params object[] lines)
    {
        var response = await client.PostAsJsonAsync($"{DispensesUrl}/preview", new { lines });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PreviewDispenseQueryDto>())!;
    }

    /// <summary>Current packs of a stock item, read from the database in a fresh scope.</summary>
    private async Task<int> QuantityAsync(int stockItemId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
        return (await db.StockItems.AsNoTracking().SingleAsync(x => x.Id == stockItemId)).Quantity;
    }

    /// <summary>A medication name no other test uses, letters only (e.g. "Izdavanje kqzmbtaewd").</summary>
    private static string UniqueName() => "Izdavanje " + new string(Guid.NewGuid().ToString("N")
        .Select(c => (char)('a' + c % 26)).Take(10).ToArray());

    /// <summary>Creates an active medication through the API (administrator) and returns its Id and name.</summary>
    private static async Task<(int Id, string Name)> NewMedicationAsync(HttpClient admin, bool prescriptionOnly)
    {
        var name = UniqueName();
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
            isPrescriptionOnly = prescriptionOnly,
            minStockLevel = 0,
            manufacturerId,
            dosageFormId
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return ((await response.Content.ReadFromJsonAsync<CreatedResponse>())!.Id, name);
    }

    /// <summary>
    /// Writes one batch and its stock item straight into the test database (the Domain methods a goods receipt uses) and
    /// returns the stock item's Id and the lot number. <paramref name="recalled"/> sets Batch.IsRecalled, which has no
    /// public method yet (batch recall is reserve R1), through EF's property API.
    /// </summary>
    private async Task<(int StockItemId, string Lot)> SeedStockAsync(
        int pharmacyId, int medicationId, DateOnly expiry, int quantity, decimal unitCost = 2m, bool recalled = false)
    {
        var lot = $"D{Guid.NewGuid():N}"[..9].ToUpperInvariant();

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();

        var batch = BatchEntity.Create(medicationId, lot, Today.AddDays(-400), expiry);
        var stock = StockItemEntity.Create(pharmacyId, batch);
        stock.Receive(quantity, unitCost);

        db.StockItems.Add(stock); // the new batch is saved with it (navigation)
        if (recalled)
            db.Entry(batch).Property(x => x.IsRecalled).CurrentValue = true;

        await db.SaveChangesAsync();
        return (stock.Id, lot);
    }

    /// <summary>A new pharmacy and one new employee in it (manager or pharmacist), logged in.</summary>
    private async Task<(int PharmacyId, HttpClient Client)> NewPharmacyWithStaffAsync(HttpClient admin, UserRole role)
    {
        var pharmacy = await admin.PostAsJsonAsync("api/pharmacies", new
        {
            name = "Apoteka Izdavanje",
            code = $"I{Guid.NewGuid():N}"[..9].ToUpperInvariant(),
            address = "Titova 7",
            phone = "+387 33 111 666",
            cityId = 1
        });
        pharmacy.EnsureSuccessStatusCode();
        var pharmacyId = (await pharmacy.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;

        var email = $"i{Guid.NewGuid():N}@polica.local";
        var employee = await admin.PostAsJsonAsync("api/employees", new
        {
            firstname = "Test",
            lastname = "Izdavanje",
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
