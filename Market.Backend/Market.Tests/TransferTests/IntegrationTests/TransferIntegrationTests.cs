using Market.Application.Modules.CodeLists.DosageForms.Queries.Lookup;
using Market.Application.Modules.CodeLists.Manufacturers.Queries.Lookup;
using Market.Application.Modules.Transfers.Queries.List;
using Market.Application.Modules.Transfers.Queries.Source;
using Market.Domain.Entities.Identity;
using Market.Domain.Entities.Stock;
using Market.Domain.Entities.Transfers;
using Market.Shared.Dtos;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;

namespace Market.Tests.TransferTests.IntegrationTests;

/// <summary>
/// Polica (#18): transfer request and approval through the real HTTP pipeline (routing, JWT, the "Manager" policy,
/// validators, handlers, entity methods, MarketExceptionHandler) on the InMemory test database.
/// </summary>
/// <remarks>
/// Acceptance criteria of #18 covered here:
/// <list type="bullet">
/// <item>only the destination manager may approve / reject, and the API enforces it (403 for everybody else);</item>
/// <item>invalid transitions are rejected by the API (409);</item>
/// <item>stock quantities do NOT change (the stock item and its movements are checked in the database).</item>
/// </list>
/// Plus the business rules of the request (400 field errors) and the pharmacy scoping of the list.
/// Every test creates its own pharmacies and managers (a pharmacy may have one active manager), and its own medication
/// and batches, because all test classes share one database. Batches are seeded straight into the database with the
/// Domain methods, as in the #17 tests: a goods receipt cannot create a batch this close to expiry.
/// Partial class (#19): the shipping and receipt tests are in TransferIntegrationTests.Shipment.cs and use the same
/// helpers below (setup, employees, seeding).
/// </remarks>
[Collection(IntegrationTestCollection.Name)]
public partial class TransferIntegrationTests(CustomWebApplicationFactory<Program> factory)
{
    private const string Url = "api/transfers";
    private const string Password = "Lozinka123";

    /// <summary>"Today" as the API sees it (the Sarajevo date, AppTimeProvider #5).</summary>
    private static DateOnly Today => DateOnly.FromDateTime(
        TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, "Europe/Sarajevo"));

    private sealed record CreatedResponse(int Id);

    private sealed record PageResultDto<T>(List<T> Items, int TotalItems);

    // === The main path ===

    [Fact]
    public async Task RequestThenApprove_ShowsOnBothTabs_AndStockDoesNotChange()
    {
        var setup = await NewSetupAsync(quantity: 20);

        var id = await RequestAsync(setup.SourceManager, setup.StockItemId, setup.Destination, 8, "Rok ističe za 25 dana");

        // The source sees it on its OUTGOING tab, the destination on its INCOMING tab, both as Requested.
        var outgoing = await SingleAsync(setup.SourceManager, $"?direction={(int)TransferDirection.Outgoing}", id);
        Assert.Equal(StockTransferStatus.Requested, outgoing.Status);
        Assert.Equal(setup.Source, outgoing.FromPharmacyId);
        Assert.Equal(setup.Destination, outgoing.ToPharmacyId);
        Assert.Equal(8, outgoing.Quantity);
        Assert.Equal("Rok ističe za 25 dana", outgoing.Reason);
        Assert.Equal(25, outgoing.DaysLeft);
        Assert.Null(outgoing.ApprovedAt);

        Assert.Equal(StockTransferStatus.Requested,
            (await SingleAsync(setup.DestinationManager, $"?direction={(int)TransferDirection.Incoming}", id)).Status);

        // The destination manager approves.
        Assert.Equal(HttpStatusCode.NoContent, (await setup.DestinationManager.PostAsync($"{Url}/{id}/approve", null)).StatusCode);

        var approved = await SingleAsync(setup.SourceManager, $"?direction={(int)TransferDirection.Outgoing}", id);
        Assert.Equal(StockTransferStatus.Approved, approved.Status);
        Assert.NotNull(approved.ApprovedAt);
        Assert.Equal("Test Destination", approved.ApprovedByName);

        // Acceptance criterion of #18: stock quantities do NOT change, and no StockMovement is written.
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
        Assert.Equal(20, (await db.StockItems.SingleAsync(x => x.Id == setup.StockItemId)).Quantity);
        Assert.False(await db.StockMovements.AnyAsync(x => x.StockItemId == setup.StockItemId));
    }

    [Fact]
    public async Task Reject_NeedsANote_AndTheSourceSeesIt()
    {
        var setup = await NewSetupAsync(quantity: 20);
        var id = await RequestAsync(setup.SourceManager, setup.StockItemId, setup.Destination, 5, "Višak zalihe");

        // Issue #18: rejection note required.
        var withoutNote = await setup.DestinationManager.PostAsJsonAsync($"{Url}/{id}/reject", new { rejectionNote = "  " });
        await AssertSingleFieldErrorAsync(withoutNote, "rejectionNote");

        var rejected = await setup.DestinationManager.PostAsJsonAsync($"{Url}/{id}/reject",
            new { rejectionNote = "Imamo dovoljno zalihe do kraja roka" });
        Assert.Equal(HttpStatusCode.NoContent, rejected.StatusCode);

        var row = await SingleAsync(setup.SourceManager, $"?direction={(int)TransferDirection.Outgoing}", id);
        Assert.Equal(StockTransferStatus.Rejected, row.Status);
        Assert.Equal("Imamo dovoljno zalihe do kraja roka", row.RejectionNote);
        Assert.Equal("Test Destination", row.ApprovedByName); // who decided
    }

    [Fact]
    public async Task Cancel_BySourceManager_FromRequestedAndFromApproved()
    {
        var setup = await NewSetupAsync(quantity: 20);
        var requested = await RequestAsync(setup.SourceManager, setup.StockItemId, setup.Destination, 3, "razlog");
        var approved = await RequestAsync(setup.SourceManager, setup.StockItemId, setup.Destination, 4, "razlog");
        Assert.Equal(HttpStatusCode.NoContent, (await setup.DestinationManager.PostAsync($"{Url}/{approved}/approve", null)).StatusCode);

        // The destination manager cannot cancel: request and cancel belong to the source.
        Assert.Equal(HttpStatusCode.Forbidden, (await setup.DestinationManager.PostAsync($"{Url}/{requested}/cancel", null)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await setup.SourceManager.PostAsync($"{Url}/{requested}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await setup.SourceManager.PostAsync($"{Url}/{approved}/cancel", null)).StatusCode);

        var rows = await ListAsync(setup.SourceManager, $"?direction={(int)TransferDirection.Outgoing}");
        Assert.All(rows.Items.Where(x => x.Id == requested || x.Id == approved),
            x => Assert.Equal(StockTransferStatus.Cancelled, x.Status));
    }

    // === Roles: acceptance criterion "only the destination manager sees Approve/Reject; API enforces it" ===

    [Fact]
    public async Task ApproveAndReject_OnlyByTheDestinationManager()
    {
        var setup = await NewSetupAsync(quantity: 20);
        var id = await RequestAsync(setup.SourceManager, setup.StockItemId, setup.Destination, 5, "razlog");

        var admin = await factory.GetAuthenticatedClientAsync();
        var destinationPharmacist = await NewEmployeeAsync(admin, setup.Destination, UserRole.Pharmacist, "Pharmacist");
        var otherManager = await NewEmployeeAsync(admin, await NewPharmacyAsync(admin), UserRole.Manager, "Other");

        // The source manager (its own request), a manager elsewhere: the handler's check → 403.
        // The destination's pharmacist and the administrator: the "Manager" policy → 403.
        foreach (var client in new[] { setup.SourceManager, otherManager, destinationPharmacist, admin })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"{Url}/{id}/approve", null)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,
                (await client.PostAsJsonAsync($"{Url}/{id}/reject", new { rejectionNote = "ne" })).StatusCode);
        }

        // Still waiting for the real destination manager.
        Assert.Equal(StockTransferStatus.Requested,
            (await SingleAsync(setup.DestinationManager, $"?direction={(int)TransferDirection.Incoming}", id)).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await setup.DestinationManager.PostAsync($"{Url}/{id}/approve", null)).StatusCode);
    }

    [Fact]
    public async Task Request_OnlyTheSourceManager()
    {
        var setup = await NewSetupAsync(quantity: 20);
        var admin = await factory.GetAuthenticatedClientAsync();
        var sourcePharmacist = await NewEmployeeAsync(admin, setup.Source, UserRole.Pharmacist, "Pharmacist");
        var body = new { stockItemId = setup.StockItemId, toPharmacyId = setup.Destination, quantity = 2, reason = "razlog" };

        // Pharmacist and administrator: the "Manager" policy. The destination manager: the batch is not in their pharmacy.
        Assert.Equal(HttpStatusCode.Forbidden, (await sourcePharmacist.PostAsJsonAsync(Url, body)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsJsonAsync(Url, body)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await setup.DestinationManager.PostAsJsonAsync(Url, body)).StatusCode);

        // The same for step 1 of the stepper (the source query).
        Assert.Equal(HttpStatusCode.Forbidden,
            (await setup.DestinationManager.GetAsync($"{Url}/source/{setup.StockItemId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await setup.SourceManager.GetAsync($"{Url}/source/999999999")).StatusCode);
    }

    // === Acceptance criterion "invalid transitions rejected by the API" ===

    [Fact]
    public async Task InvalidTransitions_Return409()
    {
        var setup = await NewSetupAsync(quantity: 30);

        // Approved: a second approve, a reject after the approval.
        var approved = await RequestAsync(setup.SourceManager, setup.StockItemId, setup.Destination, 2, "razlog");
        Assert.Equal(HttpStatusCode.NoContent, (await setup.DestinationManager.PostAsync($"{Url}/{approved}/approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await setup.DestinationManager.PostAsync($"{Url}/{approved}/approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await setup.DestinationManager.PostAsJsonAsync($"{Url}/{approved}/reject", new { rejectionNote = "ipak ne" })).StatusCode);

        // Rejected: no approve, no cancel.
        var rejected = await RequestAsync(setup.SourceManager, setup.StockItemId, setup.Destination, 2, "razlog");
        Assert.Equal(HttpStatusCode.NoContent,
            (await setup.DestinationManager.PostAsJsonAsync($"{Url}/{rejected}/reject", new { rejectionNote = "ne" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await setup.DestinationManager.PostAsync($"{Url}/{rejected}/approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await setup.SourceManager.PostAsync($"{Url}/{rejected}/cancel", null)).StatusCode);

        // Cancelled: no second cancel, no approve.
        var cancelled = await RequestAsync(setup.SourceManager, setup.StockItemId, setup.Destination, 2, "razlog");
        Assert.Equal(HttpStatusCode.NoContent, (await setup.SourceManager.PostAsync($"{Url}/{cancelled}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await setup.SourceManager.PostAsync($"{Url}/{cancelled}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await setup.DestinationManager.PostAsync($"{Url}/{cancelled}/approve", null)).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await setup.DestinationManager.PostAsync($"{Url}/999999999/approve", null)).StatusCode);
    }

    // === Business rules of the request (400 with the field) ===

    [Fact]
    public async Task Request_Rules_ReturnFieldErrors()
    {
        var setup = await NewSetupAsync(quantity: 20);
        var admin = await factory.GetAuthenticatedClientAsync();

        // Quantity > 0 and <= available.
        await AssertSingleFieldErrorAsync(await PostRequestAsync(setup, quantity: 0), "quantity");
        await AssertSingleFieldErrorAsync(await PostRequestAsync(setup, quantity: 21), "quantity");

        // Reason required.
        await AssertSingleFieldErrorAsync(await PostRequestAsync(setup, reason: "   "), "reason");

        // Destination different from the source, and active.
        await AssertSingleFieldErrorAsync(await PostRequestAsync(setup, toPharmacyId: setup.Source), "toPharmacyId");
        var inactive = await NewPharmacyAsync(admin);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"api/pharmacies/{inactive}/deactivate", null)).StatusCode);
        await AssertSingleFieldErrorAsync(await PostRequestAsync(setup, toPharmacyId: inactive), "toPharmacyId");

        // Batch not expired: the expiry day TODAY already counts as expired (FEFO rule, #15).
        var expired = await SeedStockAsync(setup.Source, setup.MedicationId, Today, 10);
        await AssertSingleFieldErrorAsync(await PostRequestAsync(setup, stockItemId: expired), "stockItemId");

        var source = await setup.SourceManager.GetFromJsonAsync<GetTransferSourceQueryDto>($"{Url}/source/{expired}");
        Assert.False(source!.CanBeMoved);
        Assert.Equal(0, source.DaysLeft);

        // Nothing was created by the rejected requests.
        Assert.Equal(0, (await ListAsync(setup.SourceManager, $"?direction={(int)TransferDirection.Outgoing}")).TotalItems);
    }

    [Fact]
    public async Task OpenTransfers_ReduceTheAvailableQuantity_UntilCancelled()
    {
        var setup = await NewSetupAsync(quantity: 20);

        var first = await RequestAsync(setup.SourceManager, setup.StockItemId, setup.Destination, 15, "razlog");

        // 20 on the shelf, 15 promised → 5 available; asking for 6 more is refused.
        var source = await setup.SourceManager.GetFromJsonAsync<GetTransferSourceQueryDto>($"{Url}/source/{setup.StockItemId}");
        Assert.Equal(20, source!.Quantity);
        Assert.Equal(15, source.OpenTransferQuantity);
        Assert.Equal(5, source.AvailableQuantity);
        Assert.True(source.CanBeMoved);
        await AssertSingleFieldErrorAsync(await PostRequestAsync(setup, quantity: 6), "quantity");

        // An APPROVED transfer still promises its packs (they leave only at Ship, #19).
        Assert.Equal(HttpStatusCode.NoContent, (await setup.DestinationManager.PostAsync($"{Url}/{first}/approve", null)).StatusCode);
        await AssertSingleFieldErrorAsync(await PostRequestAsync(setup, quantity: 6), "quantity");

        // Cancelled → the packs are free again.
        Assert.Equal(HttpStatusCode.NoContent, (await setup.SourceManager.PostAsync($"{Url}/{first}/cancel", null)).StatusCode);
        source = await setup.SourceManager.GetFromJsonAsync<GetTransferSourceQueryDto>($"{Url}/source/{setup.StockItemId}");
        Assert.Equal(20, source!.AvailableQuantity);
        Assert.Equal(HttpStatusCode.Created, (await PostRequestAsync(setup, quantity: 20)).StatusCode);
    }

    // === List scoping ===

    [Fact]
    public async Task List_IsScopedToTheOwnPharmacy_AdministratorSeesAll()
    {
        var setup = await NewSetupAsync(quantity: 20);
        var id = await RequestAsync(setup.SourceManager, setup.StockItemId, setup.Destination, 5, "razlog");
        var admin = await factory.GetAuthenticatedClientAsync();
        var otherManager = await NewEmployeeAsync(admin, await NewPharmacyAsync(admin), UserRole.Manager, "Other");

        // A pharmacy that is neither the source nor the destination does not see it at all.
        Assert.DoesNotContain((await ListAsync(otherManager, "")).Items, x => x.Id == id);

        // For the source it is outgoing only, for the destination incoming only.
        Assert.DoesNotContain((await ListAsync(setup.SourceManager, $"?direction={(int)TransferDirection.Incoming}")).Items, x => x.Id == id);
        Assert.DoesNotContain((await ListAsync(setup.DestinationManager, $"?direction={(int)TransferDirection.Outgoing}")).Items, x => x.Id == id);

        // The administrator: the whole chain, and by pharmacy (either side).
        Assert.Contains((await ListAsync(admin, $"?pharmacyId={setup.Destination}")).Items, x => x.Id == id);
        Assert.Contains((await ListAsync(admin, $"?pharmacyId={setup.Source}&status={(int)StockTransferStatus.Requested}")).Items,
            x => x.Id == id);

        // Unknown status number: 400, not an empty list.
        Assert.Equal(HttpStatusCode.BadRequest, (await setup.SourceManager.GetAsync($"{Url}?status=9")).StatusCode);
    }

    // === Helpers ===

    /// <summary>
    /// Two fresh pharmacies with a manager each (logged in), and one batch of a new medication in the SOURCE pharmacy:
    /// 25 days to expiry (inside the alert thresholds, the typical transfer candidate).
    /// </summary>
    private async Task<Setup> NewSetupAsync(int quantity)
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var medicationId = await NewMedicationAsync(admin);

        var source = await NewPharmacyAsync(admin);
        var destination = await NewPharmacyAsync(admin);

        return new Setup(
            source,
            destination,
            medicationId,
            await SeedStockAsync(source, medicationId, Today.AddDays(25), quantity),
            await NewEmployeeAsync(admin, source, UserRole.Manager, "Source"),
            await NewEmployeeAsync(admin, destination, UserRole.Manager, "Destination"));
    }

    private sealed record Setup(
        int Source,
        int Destination,
        int MedicationId,
        int StockItemId,
        HttpClient SourceManager,
        HttpClient DestinationManager);

    /// <summary>POST api/transfers with the setup's values unless a test overrides one; returns the raw response.</summary>
    private static Task<HttpResponseMessage> PostRequestAsync(
        Setup setup, int? stockItemId = null, int? toPharmacyId = null, int quantity = 5, string reason = "Rok ističe") =>
        setup.SourceManager.PostAsJsonAsync(Url, new
        {
            stockItemId = stockItemId ?? setup.StockItemId,
            toPharmacyId = toPharmacyId ?? setup.Destination,
            quantity,
            reason
        });

    /// <summary>A successful request (201); returns the new transfer's Id.</summary>
    private static async Task<int> RequestAsync(HttpClient manager, int stockItemId, int toPharmacyId, int quantity, string reason)
    {
        var response = await manager.PostAsJsonAsync(Url, new { stockItemId, toPharmacyId, quantity, reason });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;
    }

    /// <summary>One page (page size 100) of the user's transfers with the given query string.</summary>
    private static async Task<PageResultDto<ListStockTransfersQueryDto>> ListAsync(HttpClient client, string query)
    {
        var separator = query.Length == 0 ? "?" : "&";
        return (await client.GetFromJsonAsync<PageResultDto<ListStockTransfersQueryDto>>(
            $"{Url}{query}{separator}paging.pageSize=100"))!;
    }

    /// <summary>The row of transfer <paramref name="id"/> in the given list; fails when it is not there.</summary>
    private static async Task<ListStockTransfersQueryDto> SingleAsync(HttpClient client, string query, int id) =>
        Assert.Single((await ListAsync(client, query)).Items, x => x.Id == id);

    /// <summary>400 "validation.error" with exactly one field error, on <paramref name="field"/> (camelCase).</summary>
    private static async Task AssertSingleFieldErrorAsync(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorDto>();
        Assert.Equal(field, Assert.Single(error!.Errors!).Field);
    }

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
            code = $"R{Guid.NewGuid():N}"[..9].ToUpperInvariant(),
            address = "Titova 18",
            phone = "+387 33 111 818",
            cityId = 1
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;
    }

    /// <summary>A new employee (manager or pharmacist) of the pharmacy, logged in. The last name shows in the list.</summary>
    private async Task<HttpClient> NewEmployeeAsync(HttpClient admin, int pharmacyId, UserRole role, string lastname)
    {
        var email = $"r{Guid.NewGuid():N}@polica.local";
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
    /// cannot create a batch this close to expiry). Returns the stock item's Id.
    /// </summary>
    private async Task<int> SeedStockAsync(int pharmacyId, int medicationId, DateOnly expiry, int quantity)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();

        var batch = BatchEntity.Create(medicationId, $"R{Guid.NewGuid():N}"[..9], Today.AddDays(-400), expiry);
        var stock = StockItemEntity.Create(pharmacyId, batch);
        stock.Receive(quantity, 2m);

        db.StockItems.Add(stock);
        await db.SaveChangesAsync();
        return stock.Id;
    }
}
