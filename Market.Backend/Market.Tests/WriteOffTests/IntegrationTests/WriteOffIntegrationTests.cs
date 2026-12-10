using Market.Application.Modules.CodeLists.DosageForms.Queries.Lookup;
using Market.Application.Modules.CodeLists.Manufacturers.Queries.Lookup;
using Market.Application.Modules.WriteOffs.Queries.List;
using Market.Application.Modules.WriteOffs.Queries.Losses;
using Market.Application.Modules.WriteOffs.Queries.Source;
using Market.Domain.Entities.Dispensing;
using Market.Domain.Entities.Identity;
using Market.Domain.Entities.Stock;
using Market.Domain.Entities.WriteOffs;
using Market.Shared.Dtos;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;

namespace Market.Tests.WriteOffTests.IntegrationTests;

/// <summary>
/// Polica (#20): write-offs through the real HTTP pipeline (routing, JWT, the "PharmacyStaff" / "Manager" /
/// "AdminOrManager" policies, validators, handlers, entity methods, MarketExceptionHandler) on the InMemory test database.
/// </summary>
/// <remarks>
/// Acceptance criteria of #20 covered here:
/// <list type="bullet">
/// <item>an approved write-off reduces stock and appears in the loss report (with the right total);</item>
/// <item>pending proposals cannot exceed the stock together;</item>
/// <item>a pharmacist cannot approve: the API returns 403;</item>
/// <item>the note is enforced for reasons that require it;</item>
/// </list>
/// plus the manual test of the issue (two proposals that together exceed the stock, approve one, reject one, report
/// totals), the re-check at approval, the alert resolution (#16), the deferred #6 rule (a reason in use cannot be
/// deleted) and the scoping of the list and the report.
/// Every test creates its own pharmacy, staff, medication, batch and reasons, because all test classes share one
/// database; the report is then scoped to that pharmacy, so its totals are exact.
/// Not covered here: an approval racing with a dispense on the same RowVersion (the InMemory provider does not generate
/// rowversion values); that check is manual on SQL Server, as in #15 and #19.
/// </remarks>
[Collection(IntegrationTestCollection.Name)]
public class WriteOffIntegrationTests(CustomWebApplicationFactory<Program> factory)
{
    private const string Url = "api/write-offs";
    private const string Password = "Lozinka123";

    /// <summary>"Today" as the API sees it (the Sarajevo date, AppTimeProvider #5).</summary>
    private static DateOnly Today => DateOnly.FromDateTime(
        TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, "Europe/Sarajevo"));

    private sealed record CreatedResponse(int Id);

    private sealed record PageResultDto<T>(List<T> Items, int TotalItems);

    private sealed record LossReportDto(PageResultDto<LossReportRowDto> Rows, decimal TotalLoss, int TotalQuantity);

    // === The main path: propose → approve → stock down → loss report ===

    [Fact]
    public async Task ProposeThenApprove_ReducesStock_AndAppearsInTheLossReport()
    {
        // An EXPIRED batch (the main use case): 10 packs at 2.00 KM.
        var setup = await NewSetupAsync(quantity: 10, unitCost: 2.00m, expiry: Today.AddDays(-3));

        var id = await ProposeAsync(setup.Pharmacist, setup.StockItemId, setup.ExpiredReason, 6);

        // The manager sees it as Pending, with the current cost for the approval modal (6 × 2.00 = 12.00).
        var pending = await SingleAsync(setup.Manager, $"?status={(int)WriteOffStatus.Pending}", id);
        Assert.Equal(6, pending.Quantity);
        Assert.Equal(10, pending.StockQuantity);
        Assert.Equal(2.00m, pending.CurrentUnitCost);
        Assert.Null(pending.Loss);
        Assert.Equal(-3, pending.DaysLeft);
        Assert.Equal(10, await StockQuantityAsync(setup.StockItemId)); // a proposal does not change the stock

        Assert.Equal(HttpStatusCode.NoContent, (await setup.Manager.PostAsync($"{Url}/{id}/approve", null)).StatusCode);

        // The stock went down, with its log entry linked to the write-off.
        Assert.Equal(4, await StockQuantityAsync(setup.StockItemId));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
            var movement = await db.StockMovements.SingleAsync(x => x.WriteOffId == id);
            Assert.Equal(StockMovementType.WriteOff, movement.Type);
            Assert.Equal(-6, movement.QuantityChange);
            Assert.Equal(setup.StockItemId, movement.StockItemId);
        }

        var approved = await SingleAsync(setup.Manager, "", id);
        Assert.Equal(WriteOffStatus.Approved, approved.Status);
        Assert.Equal(2.00m, approved.UnitCostSnapshot);
        Assert.Equal(12.00m, approved.Loss);
        Assert.Equal("Test Manager", approved.ApprovedByName);

        // The loss report (default range = the last 12 months, today included) has it, and the total is the loss.
        var report = await LossesAsync(setup.Manager, "");
        var row = Assert.Single(report.Rows.Items);
        Assert.Equal(id, row.Id);
        Assert.Equal(6, row.Quantity);
        Assert.Equal(2.00m, row.UnitCost);
        Assert.Equal(12.00m, row.Loss);
        Assert.Equal(12.00m, report.TotalLoss);
        Assert.Equal(6, report.TotalQuantity);
    }

    // === The manual test of the issue: two proposals that exceed the stock together, approve one, reject one ===

    [Fact]
    public async Task PendingProposals_CannotExceedTheStockTogether_ApproveOne_RejectOne_ReportTotals()
    {
        var setup = await NewSetupAsync(quantity: 10, unitCost: 3.00m, expiry: Today.AddDays(-1));

        var first = await ProposeAsync(setup.Pharmacist, setup.StockItemId, setup.ExpiredReason, 6);

        // 10 on the shelf, 6 already proposed → 5 more is refused (400 on "quantity"), 4 is accepted.
        await AssertSingleFieldErrorAsync(
            await PostProposalAsync(setup.Pharmacist, setup.StockItemId, setup.ExpiredReason, 5, null), "quantity");
        var second = await ProposeAsync(setup.Manager, setup.StockItemId, setup.ExpiredReason, 4);

        // The dialog's source query agrees: nothing left to propose.
        var source = await setup.Pharmacist.GetFromJsonAsync<GetWriteOffSourceQueryDto>($"{Url}/source/{setup.StockItemId}");
        Assert.Equal(10, source!.Quantity);
        Assert.Equal(10, source.PendingWriteOffQuantity);
        Assert.Equal(0, source.AvailableQuantity);

        // Approve the first, reject the second (with a note).
        Assert.Equal(HttpStatusCode.NoContent, (await setup.Manager.PostAsync($"{Url}/{first}/approve", null)).StatusCode);
        await AssertSingleFieldErrorAsync(
            await setup.Manager.PostAsJsonAsync($"{Url}/{second}/reject", new { rejectionNote = "  " }), "rejectionNote");
        Assert.Equal(HttpStatusCode.NoContent,
            (await setup.Manager.PostAsJsonAsync($"{Url}/{second}/reject", new { rejectionNote = "Pakovanja su ispravna" })).StatusCode);

        Assert.Equal(4, await StockQuantityAsync(setup.StockItemId)); // only the approved 6 left the shelf
        var rejected = await SingleAsync(setup.Pharmacist, "", second);
        Assert.Equal(WriteOffStatus.Rejected, rejected.Status);
        Assert.Equal("Pakovanja su ispravna", rejected.RejectionNote);
        Assert.Null(rejected.Loss);

        // The report: only the approved one, 6 × 3.00 = 18.00 KM.
        var report = await LossesAsync(setup.Manager, "");
        Assert.Equal(first, Assert.Single(report.Rows.Items).Id);
        Assert.Equal(18.00m, report.TotalLoss);
        Assert.Equal(6, report.TotalQuantity);

        // After the rejection the 4 packs on the shelf can be proposed again.
        Assert.Equal(HttpStatusCode.Created,
            (await PostProposalAsync(setup.Pharmacist, setup.StockItemId, setup.ExpiredReason, 4, null)).StatusCode);
    }

    // === "On approval: re-check quantity" ===

    [Fact]
    public async Task Approve_AfterPacksWereDispensed_Returns409_AndNothingChanges()
    {
        // A batch that is still sellable, so FEFO can dispense from it.
        var setup = await NewSetupAsync(quantity: 10, unitCost: 2.00m, expiry: Today.AddDays(20));
        var id = await ProposeAsync(setup.Pharmacist, setup.StockItemId, setup.ExpiredReason, 8);

        Assert.Equal(HttpStatusCode.Created, (await DispenseAsync(setup.Pharmacist, setup.MedicationId, 5)).StatusCode);

        var approve = await setup.Manager.PostAsync($"{Url}/{id}/approve", null);
        Assert.Equal(HttpStatusCode.Conflict, approve.StatusCode);
        Assert.Contains("5", (await approve.Content.ReadFromJsonAsync<ErrorDto>())!.Message);

        Assert.Equal(5, await StockQuantityAsync(setup.StockItemId));
        Assert.Equal(WriteOffStatus.Pending, (await SingleAsync(setup.Manager, "", id)).Status);
    }

    // === "Note enforced for reasons that require it" ===

    [Fact]
    public async Task Note_IsRequired_OnlyForReasonsThatRequireIt()
    {
        var setup = await NewSetupAsync(quantity: 10, unitCost: 2.00m, expiry: Today.AddDays(-1));
        var admin = await factory.GetAuthenticatedClientAsync();
        var otherReason = await NewReasonAsync(admin, requiresNote: true);

        await AssertSingleFieldErrorAsync(
            await PostProposalAsync(setup.Pharmacist, setup.StockItemId, otherReason, 1, "   "), "note");

        Assert.Equal(HttpStatusCode.Created,
            (await PostProposalAsync(setup.Pharmacist, setup.StockItemId, otherReason, 1, "Pakovanja oštećena pri istovaru")).StatusCode);

        // A reason without the requirement: no note is fine.
        Assert.Equal(HttpStatusCode.Created,
            (await PostProposalAsync(setup.Pharmacist, setup.StockItemId, setup.ExpiredReason, 1, null)).StatusCode);

        // Unknown reason and too many packs: field errors too.
        await AssertSingleFieldErrorAsync(
            await PostProposalAsync(setup.Pharmacist, setup.StockItemId, 999999999, 1, null), "writeOffReasonId");
        await AssertSingleFieldErrorAsync(
            await PostProposalAsync(setup.Pharmacist, setup.StockItemId, setup.ExpiredReason, 9, null), "quantity");
    }

    // === Roles: "pharmacist cannot approve; API returns 403" ===

    [Fact]
    public async Task OnlyTheManagerOfThePharmacy_Decides_PharmacistAndOthersGet403()
    {
        var setup = await NewSetupAsync(quantity: 10, unitCost: 2.00m, expiry: Today.AddDays(-1));
        var admin = await factory.GetAuthenticatedClientAsync();
        var other = await NewPharmacyAsync(admin);
        var otherManager = await NewEmployeeAsync(admin, other, UserRole.Manager, "Other");
        var otherPharmacist = await NewEmployeeAsync(admin, other, UserRole.Pharmacist, "OtherPharmacist");
        var id = await ProposeAsync(setup.Pharmacist, setup.StockItemId, setup.ExpiredReason, 3);

        // The pharmacist and the administrator: the "Manager" policy. A manager elsewhere: the handler's check.
        foreach (var client in new[] { setup.Pharmacist, admin, otherManager })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"{Url}/{id}/approve", null)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,
                (await client.PostAsJsonAsync($"{Url}/{id}/reject", new { rejectionNote = "ne" })).StatusCode);
        }
        Assert.Equal(10, await StockQuantityAsync(setup.StockItemId));

        // Proposing: only the staff of the batch's pharmacy (the administrator has no pharmacy).
        foreach (var client in new[] { admin, otherManager, otherPharmacist })
        {
            Assert.Equal(HttpStatusCode.Forbidden,
                (await PostProposalAsync(client, setup.StockItemId, setup.ExpiredReason, 1, null)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await otherPharmacist.GetAsync($"{Url}/source/{setup.StockItemId}")).StatusCode);

        // The loss report is not for pharmacists.
        Assert.Equal(HttpStatusCode.Forbidden, (await setup.Pharmacist.GetAsync($"{Url}/losses")).StatusCode);

        // The list: another pharmacy does not see it; the administrator does.
        Assert.DoesNotContain((await ListAsync(otherManager, "")).Items, x => x.Id == id);
        Assert.Contains((await ListAsync(admin, $"?pharmacyId={setup.PharmacyId}")).Items, x => x.Id == id);

        // The pharmacy's manager may decide (here: approve).
        Assert.Equal(HttpStatusCode.NoContent, (await setup.Manager.PostAsync($"{Url}/{id}/approve", null)).StatusCode);
    }

    // === Invalid transitions (409) ===

    [Fact]
    public async Task InvalidTransitions_Return409()
    {
        var setup = await NewSetupAsync(quantity: 10, unitCost: 2.00m, expiry: Today.AddDays(-1));

        var approved = await ProposeAsync(setup.Pharmacist, setup.StockItemId, setup.ExpiredReason, 2);
        Assert.Equal(HttpStatusCode.NoContent, (await setup.Manager.PostAsync($"{Url}/{approved}/approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await setup.Manager.PostAsync($"{Url}/{approved}/approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await setup.Manager.PostAsJsonAsync($"{Url}/{approved}/reject", new { rejectionNote = "ipak ne" })).StatusCode);
        Assert.Equal(8, await StockQuantityAsync(setup.StockItemId)); // taken off only once

        var rejected = await ProposeAsync(setup.Pharmacist, setup.StockItemId, setup.ExpiredReason, 2);
        Assert.Equal(HttpStatusCode.NoContent,
            (await setup.Manager.PostAsJsonAsync($"{Url}/{rejected}/reject", new { rejectionNote = "ne" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await setup.Manager.PostAsync($"{Url}/{rejected}/approve", null)).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await setup.Manager.PostAsync($"{Url}/999999999/approve", null)).StatusCode);
    }

    // === Expiry alerts (#16): "set alert Resolution = WrittenOff if the stock item reaches zero" ===

    [Fact]
    public async Task ApprovingTheLastPacks_ResolvesTheOpenAlerts_AsWrittenOff()
    {
        var setup = await NewSetupAsync(quantity: 10, unitCost: 2.00m, expiry: Today.AddDays(-1));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
            db.ExpiryAlerts.Add(ExpiryAlertEntity.Raise(setup.StockItemId, ExpiryAlertLevel.Expired, DateTime.UtcNow));
            await db.SaveChangesAsync();
        }

        // 4 of 10: packs remain, the alert stays open.
        var first = await ProposeAsync(setup.Pharmacist, setup.StockItemId, setup.ExpiredReason, 4);
        Assert.Equal(HttpStatusCode.NoContent, (await setup.Manager.PostAsync($"{Url}/{first}/approve", null)).StatusCode);
        Assert.All(await AlertResolutionsAsync(setup.StockItemId), x => Assert.Equal(ExpiryAlertResolution.None, x));

        // The other 6: the shelf is empty → WrittenOff.
        var second = await ProposeAsync(setup.Pharmacist, setup.StockItemId, setup.ExpiredReason, 6);
        Assert.Equal(HttpStatusCode.NoContent, (await setup.Manager.PostAsync($"{Url}/{second}/approve", null)).StatusCode);
        Assert.Equal(0, await StockQuantityAsync(setup.StockItemId));
        Assert.All(await AlertResolutionsAsync(setup.StockItemId), x => Assert.Equal(ExpiryAlertResolution.WrittenOff, x));
    }

    // === Deferred check from #6: a write-off reason in use cannot be deleted ===

    [Fact]
    public async Task ReasonInUse_CannotBeDeleted_UnusedReasonCan()
    {
        var setup = await NewSetupAsync(quantity: 10, unitCost: 2.00m, expiry: Today.AddDays(-1));
        var admin = await factory.GetAuthenticatedClientAsync();
        var unused = await NewReasonAsync(admin, requiresNote: false);

        // setup.ExpiredReason is used by a (still pending) write-off → 409, with the reason in the message.
        await ProposeAsync(setup.Pharmacist, setup.StockItemId, setup.ExpiredReason, 1);
        var inUse = await admin.DeleteAsync($"api/write-off-reasons/{setup.ExpiredReason}");
        Assert.Equal(HttpStatusCode.Conflict, inUse.StatusCode);
        Assert.Contains("koristi", (await inUse.Content.ReadFromJsonAsync<ErrorDto>())!.Message);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"api/write-off-reasons/{unused}")).StatusCode);
    }

    // === Loss report filters ===

    [Fact]
    public async Task LossReport_FiltersByMonthRangeReasonAndPharmacy()
    {
        var setup = await NewSetupAsync(quantity: 10, unitCost: 2.50m, expiry: Today.AddDays(-1));
        var admin = await factory.GetAuthenticatedClientAsync();
        var otherReason = await NewReasonAsync(admin, requiresNote: false);

        var expired = await ProposeAsync(setup.Pharmacist, setup.StockItemId, setup.ExpiredReason, 2); // 5.00 KM
        var damaged = await ProposeAsync(setup.Pharmacist, setup.StockItemId, otherReason, 4); // 10.00 KM
        foreach (var id in new[] { expired, damaged })
            Assert.Equal(HttpStatusCode.NoContent, (await setup.Manager.PostAsync($"{Url}/{id}/approve", null)).StatusCode);

        // The current month only: both, 15.00 KM.
        var thisMonth = $"{Today.Year:D4}-{Today.Month:D2}-01";
        var both = await LossesAsync(setup.Manager, $"?fromMonth={thisMonth}&toMonth={thisMonth}");
        Assert.Equal(15.00m, both.TotalLoss);
        Assert.Equal(2, both.Rows.TotalItems);

        // One reason: only its write-off.
        var byReason = await LossesAsync(setup.Manager, $"?writeOffReasonId={otherReason}");
        Assert.Equal(damaged, Assert.Single(byReason.Rows.Items).Id);
        Assert.Equal(10.00m, byReason.TotalLoss);

        // A range in the past: nothing, total 0.
        var past = await LossesAsync(setup.Manager, "?fromMonth=2020-01-01&toMonth=2020-12-01");
        Assert.Empty(past.Rows.Items);
        Assert.Equal(0m, past.TotalLoss);

        // The totals cover ALL rows of the filter, not only the page (page size 1 → one row, total still 15.00).
        var firstPage = await LossesAsync(setup.Manager, "?paging.pageSize=1");
        Assert.Single(firstPage.Rows.Items);
        Assert.Equal(15.00m, firstPage.TotalLoss);

        // The administrator filters by pharmacy; a range that runs backwards is a 400.
        Assert.Equal(15.00m, (await LossesAsync(admin, $"?pharmacyId={setup.PharmacyId}")).TotalLoss);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await setup.Manager.GetAsync($"{Url}/losses?fromMonth=2026-06-01&toMonth=2026-05-01")).StatusCode);
    }

    // === Helpers ===

    /// <summary>
    /// A fresh pharmacy with a manager and a pharmacist (logged in), a new medication with ONE batch in that pharmacy, and
    /// a new write-off reason without the note requirement.
    /// </summary>
    private async Task<Setup> NewSetupAsync(int quantity, decimal unitCost, DateOnly expiry)
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var medicationId = await NewMedicationAsync(admin);
        var pharmacyId = await NewPharmacyAsync(admin);

        return new Setup(
            pharmacyId,
            medicationId,
            await SeedStockAsync(pharmacyId, medicationId, expiry, quantity, unitCost),
            await NewReasonAsync(admin, requiresNote: false),
            await NewEmployeeAsync(admin, pharmacyId, UserRole.Manager, "Manager"),
            await NewEmployeeAsync(admin, pharmacyId, UserRole.Pharmacist, "Pharmacist"));
    }

    private sealed record Setup(
        int PharmacyId,
        int MedicationId,
        int StockItemId,
        int ExpiredReason,
        HttpClient Manager,
        HttpClient Pharmacist);

    /// <summary>POST api/write-offs; returns the raw response.</summary>
    private static Task<HttpResponseMessage> PostProposalAsync(
        HttpClient client, int stockItemId, int writeOffReasonId, int quantity, string? note) =>
        client.PostAsJsonAsync(Url, new { stockItemId, writeOffReasonId, quantity, note });

    /// <summary>A successful proposal (201); returns the new write-off's Id.</summary>
    private static async Task<int> ProposeAsync(HttpClient client, int stockItemId, int writeOffReasonId, int quantity)
    {
        var response = await PostProposalAsync(client, stockItemId, writeOffReasonId, quantity, null);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;
    }

    /// <summary>One page (page size 100) of the user's write-offs with the given query string.</summary>
    private static async Task<PageResultDto<ListWriteOffsQueryDto>> ListAsync(HttpClient client, string query)
    {
        var separator = query.Length == 0 ? "?" : "&";
        return (await client.GetFromJsonAsync<PageResultDto<ListWriteOffsQueryDto>>(
            $"{Url}{query}{separator}paging.pageSize=100"))!;
    }

    /// <summary>The row of write-off <paramref name="id"/> in the given list; fails when it is not there.</summary>
    private static async Task<ListWriteOffsQueryDto> SingleAsync(HttpClient client, string query, int id) =>
        Assert.Single((await ListAsync(client, query)).Items, x => x.Id == id);

    /// <summary>GET api/write-offs/losses with the given query string (200 expected).</summary>
    private static async Task<LossReportDto> LossesAsync(HttpClient client, string query)
    {
        var response = await client.GetAsync($"{Url}/losses{query}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<LossReportDto>())!;
    }

    /// <summary>An over-the-counter dispense of one medication in the user's own pharmacy (FEFO picks the batch).</summary>
    private static Task<HttpResponseMessage> DispenseAsync(HttpClient pharmacist, int medicationId, int quantity) =>
        pharmacist.PostAsJsonAsync("api/dispenses", new
        {
            type = DispenseType.OverTheCounter,
            prescriptionNumber = (string?)null,
            lines = new[] { new { medicationId, quantity } }
        });

    /// <summary>400 "validation.error" with exactly one field error, on <paramref name="field"/> (camelCase).</summary>
    private static async Task AssertSingleFieldErrorAsync(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorDto>();
        Assert.Equal(field, Assert.Single(error!.Errors!).Field);
    }

    /// <summary>Packs on the shelf of a stock item, read straight from the test database.</summary>
    private async Task<int> StockQuantityAsync(int stockItemId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
        return await db.StockItems.Where(x => x.Id == stockItemId).Select(x => x.Quantity).SingleAsync();
    }

    /// <summary>The Resolution of every alert of the stock item (at least one, the seeded one).</summary>
    private async Task<List<ExpiryAlertResolution>> AlertResolutionsAsync(int stockItemId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
        var resolutions = await db.ExpiryAlerts.Where(x => x.StockItemId == stockItemId).Select(x => x.Resolution).ToListAsync();
        Assert.NotEmpty(resolutions);
        return resolutions;
    }

    /// <summary>A new write-off reason through the API (unique name); returns its Id.</summary>
    private static async Task<int> NewReasonAsync(HttpClient admin, bool requiresNote)
    {
        var response = await admin.PostAsJsonAsync("api/write-off-reasons", new
        {
            name = "Razlog " + Guid.NewGuid().ToString("N")[..10],
            requiresNote
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;
    }

    /// <summary>Creates an active, over-the-counter medication through the API and returns its Id.</summary>
    private static async Task<int> NewMedicationAsync(HttpClient admin)
    {
        var name = "Otpis " + new string(Guid.NewGuid().ToString("N").Select(c => (char)('a' + c % 26)).Take(10).ToArray());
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
            name = "Apoteka Otpis",
            code = $"W{Guid.NewGuid():N}"[..9].ToUpperInvariant(),
            address = "Titova 20",
            phone = "+387 33 111 820",
            cityId = 1
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;
    }

    /// <summary>A new employee (manager or pharmacist) of the pharmacy, logged in. The last name shows in the list.</summary>
    private async Task<HttpClient> NewEmployeeAsync(HttpClient admin, int pharmacyId, UserRole role, string lastname)
    {
        var email = $"w{Guid.NewGuid():N}@polica.local";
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

    /// <summary>
    /// One batch and its stock item straight into the test database (the Domain methods a goods receipt uses; a receipt
    /// cannot create an expired batch). Returns the stock item's Id.
    /// </summary>
    private async Task<int> SeedStockAsync(int pharmacyId, int medicationId, DateOnly expiry, int quantity, decimal unitCost)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();

        var batch = BatchEntity.Create(medicationId, $"W{Guid.NewGuid():N}"[..9], Today.AddDays(-400), expiry);
        var stock = StockItemEntity.Create(pharmacyId, batch);
        stock.Receive(quantity, unitCost);

        db.StockItems.Add(stock);
        await db.SaveChangesAsync();
        return stock.Id;
    }
}
