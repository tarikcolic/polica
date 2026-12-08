using Market.Application.Modules.Medications.Queries.List;
using Market.Application.Modules.PurchaseOrders.Queries.GetById;
using Market.Application.Modules.PurchaseOrders.Queries.List;
using Market.Application.Modules.Suppliers.Queries.Lookup;
using Market.Domain.Entities.Identity;
using Market.Domain.Entities.PurchaseOrders;
using Market.Shared.Dtos;
using System.Net;
using System.Net.Http.Json;

namespace Market.Tests.PurchaseOrderTests.IntegrationTests;

/// <summary>
/// Polica (#12): purchase orders through the real HTTP pipeline (routing, JWT, the "AdminOrManager" and "Manager"
/// policies, MediatR, validators, handlers, the entity's transition methods, MarketExceptionHandler) on the InMemory
/// test database.
/// </summary>
/// <remarks>
/// Covers the acceptance criteria of issue #12: Draft → Sent, Cancel from Draft and from Sent, editing a sent order is
/// rejected, a manager of another pharmacy cannot see or change an order, plus the deferred supplier rule from #9.
/// The seeded manager (manager@polica.local) works in AP-01. The tests share one database, so each test creates its
/// own orders (and, where needed, its own supplier, pharmacy and second manager) and asserts only on those.
/// Order numbers come from FakePurchaseOrderNumberGenerator (CustomWebApplicationFactory), not from a SQL sequence.
/// </remarks>
[Collection(IntegrationTestCollection.Name)]
public class PurchaseOrderIntegrationTests(CustomWebApplicationFactory<Program> factory)
{
    private const string Url = "api/purchase-orders";
    private const string Password = "Lozinka123";

    /// <summary>A date safely in the future, whatever the time zone of the machine running the tests.</summary>
    private static readonly DateOnly NextWeek = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7);

    /// <summary>Body of "201 Created" (CreatedAtAction(..., new { id })).</summary>
    private sealed record CreatedResponse(int Id);

    /// <summary>Only the part of the paged response these tests read.</summary>
    private sealed record PageResultDto<T>(List<T> Items);

    // === The flow: Draft → Sent, Cancel ===

    [Fact]
    public async Task CreateDraft_Send_ThenCancel()
    {
        var manager = await ManagerAsync();
        var (supplierId, medicationIds) = await PickSupplierAndMedicationsAsync(manager, medicationCount: 2);

        // Create: 201, status Draft, a "PO-yyyy-nnnnn" number, both lines.
        var id = await CreateDraftAsync(manager, supplierId, (medicationIds[0], 10), (medicationIds[1], 5));
        var draft = await GetAsync(manager, id);
        Assert.Equal(PurchaseOrderStatus.Draft, draft.Status);
        Assert.Matches(@"^PO-\d{4}-\d{5,}$", draft.Number);
        Assert.Null(draft.OrderedAt);
        Assert.Equal(2, draft.Items.Count);

        // Send: 204, status Sent, OrderedAt set.
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsync($"{Url}/{id}/send", null)).StatusCode);
        var sent = await GetAsync(manager, id);
        Assert.Equal(PurchaseOrderStatus.Sent, sent.Status);
        Assert.NotNull(sent.OrderedAt);

        // Sending again: 409 (only a draft can be sent).
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsync($"{Url}/{id}/send", null)).StatusCode);

        // Cancel from Sent (nothing received yet): 204, status Cancelled.
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsync($"{Url}/{id}/cancel", null)).StatusCode);
        Assert.Equal(PurchaseOrderStatus.Cancelled, (await GetAsync(manager, id)).Status);
    }

    [Fact]
    public async Task Cancel_FromDraft_ThenItCannotBeSent()
    {
        var manager = await ManagerAsync();
        var (supplierId, medicationIds) = await PickSupplierAndMedicationsAsync(manager, medicationCount: 1);
        var id = await CreateDraftAsync(manager, supplierId, (medicationIds[0], 3));

        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsync($"{Url}/{id}/cancel", null)).StatusCode);
        Assert.Equal(PurchaseOrderStatus.Cancelled, (await GetAsync(manager, id)).Status);

        // Cancelled is final.
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsync($"{Url}/{id}/send", null)).StatusCode);
    }

    // === Editing ===

    [Fact]
    public async Task Update_Draft_ReplacesLines_ButSentOrderIsRejectedWith409()
    {
        var manager = await ManagerAsync();
        var (supplierId, m) = await PickSupplierAndMedicationsAsync(manager, medicationCount: 3);
        var id = await CreateDraftAsync(manager, supplierId, (m[0], 10), (m[1], 5));

        // Draft: m[0] gets a new quantity, m[1] is removed, m[2] is added.
        var update = await manager.PutAsJsonAsync($"{Url}/{id}",
            OrderBody(supplierId, NextWeek, note: "Hitno", (m[0], 20), (m[2], 7)));
        Assert.Equal(HttpStatusCode.NoContent, update.StatusCode);

        var edited = await GetAsync(manager, id);
        Assert.Equal("Hitno", edited.Note);
        Assert.Equal(2, edited.Items.Count);
        Assert.Equal(20, edited.Items.Single(x => x.MedicationId == m[0]).OrderedQuantity);
        Assert.Equal(7, edited.Items.Single(x => x.MedicationId == m[2]).OrderedQuantity);
        Assert.DoesNotContain(edited.Items, x => x.MedicationId == m[1]);

        // After sending, the same (valid) edit is a conflict: acceptance criterion "editing a Sent order rejected".
        await manager.PostAsync($"{Url}/{id}/send", null);
        var afterSend = await manager.PutAsJsonAsync($"{Url}/{id}",
            OrderBody(supplierId, NextWeek, note: "Kasno", (m[0], 1)));
        Assert.Equal(HttpStatusCode.Conflict, afterSend.StatusCode);
        Assert.Equal(20, (await GetAsync(manager, id)).Items.Single(x => x.MedicationId == m[0]).OrderedQuantity);
    }

    // === Validation (400 with a field error) ===

    [Fact]
    public async Task Create_SameMedicationTwice_Returns400OnTheRepeatedLine()
    {
        var manager = await ManagerAsync();
        var (supplierId, m) = await PickSupplierAndMedicationsAsync(manager, medicationCount: 1);

        var response = await manager.PostAsJsonAsync(Url, OrderBody(supplierId, NextWeek, null, (m[0], 1), (m[0], 2)));

        await AssertSingleFieldErrorAsync(response, "items[1].medicationId");
    }

    [Fact]
    public async Task Create_WithoutLines_Returns400OnItems()
    {
        var manager = await ManagerAsync();
        var (supplierId, _) = await PickSupplierAndMedicationsAsync(manager, medicationCount: 1);

        var response = await manager.PostAsJsonAsync(Url, OrderBody(supplierId, NextWeek, null));

        await AssertSingleFieldErrorAsync(response, "items");
    }

    [Fact]
    public async Task Create_ExpectedDateInThePast_Returns400OnExpectedAt()
    {
        var manager = await ManagerAsync();
        var (supplierId, m) = await PickSupplierAndMedicationsAsync(manager, medicationCount: 1);

        var lastWeek = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-7);
        var response = await manager.PostAsJsonAsync(Url, OrderBody(supplierId, lastWeek, null, (m[0], 1)));

        await AssertSingleFieldErrorAsync(response, "expectedAt");
    }

    [Fact]
    public async Task Create_InactiveSupplier_Returns400OnSupplierId()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var manager = await ManagerAsync();
        var (_, m) = await PickSupplierAndMedicationsAsync(manager, medicationCount: 1);

        var supplierId = await CreateSupplierAsync(admin);
        Assert.Equal(HttpStatusCode.NoContent,
            (await admin.PostAsync($"api/suppliers/{supplierId}/deactivate", null)).StatusCode);

        // Issue #12: "supplier must be active" (checked in the handler, against the database).
        var response = await manager.PostAsJsonAsync(Url, OrderBody(supplierId, NextWeek, null, (m[0], 1)));

        await AssertSingleFieldErrorAsync(response, "supplierId");
    }

    // === Authorization and pharmacy scoping ===

    [Fact]
    public async Task ManagerOfAnotherPharmacy_CannotSeeOrChangeTheOrder()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var managerA = await ManagerAsync(); // AP-01
        var (supplierId, m) = await PickSupplierAndMedicationsAsync(managerA, medicationCount: 1);
        var id = await CreateDraftAsync(managerA, supplierId, (m[0], 2));

        var managerB = await NewManagerInNewPharmacyAsync(admin);

        // Read: 403 for the detail, and the order is not in B's list.
        Assert.Equal(HttpStatusCode.Forbidden, (await managerB.GetAsync($"{Url}/{id}")).StatusCode);
        var listB = await managerB.GetFromJsonAsync<PageResultDto<ListPurchaseOrdersQueryDto>>(
            $"{Url}?paging.pageSize=1000");
        Assert.DoesNotContain(listB!.Items, x => x.Id == id);

        // Change: 403 for edit, send and cancel.
        Assert.Equal(HttpStatusCode.Forbidden,
            (await managerB.PutAsJsonAsync($"{Url}/{id}", OrderBody(supplierId, NextWeek, null, (m[0], 9)))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await managerB.PostAsync($"{Url}/{id}/send", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await managerB.PostAsync($"{Url}/{id}/cancel", null)).StatusCode);

        // Nothing changed.
        var order = await GetAsync(managerA, id);
        Assert.Equal(PurchaseOrderStatus.Draft, order.Status);
        Assert.Equal(2, order.Items.Single().OrderedQuantity);
    }

    [Fact]
    public async Task Administrator_ReadsEveryPharmacy_ButCannotCreate()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var manager = await ManagerAsync();
        var (supplierId, m) = await PickSupplierAndMedicationsAsync(manager, medicationCount: 1);
        var id = await CreateDraftAsync(manager, supplierId, (m[0], 1));

        // The whole chain is visible to the administrator (read-only).
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"{Url}/{id}")).StatusCode);
        var list = await admin.GetFromJsonAsync<PageResultDto<ListPurchaseOrdersQueryDto>>($"{Url}?paging.pageSize=1000");
        Assert.Contains(list!.Items, x => x.Id == id);

        // "Manager" policy: the administrator gets 403 on every write.
        Assert.Equal(HttpStatusCode.Forbidden,
            (await admin.PostAsJsonAsync(Url, OrderBody(supplierId, NextWeek, null, (m[0], 1)))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsync($"{Url}/{id}/send", null)).StatusCode);
    }

    [Fact]
    public async Task Pharmacist_ReadsOwnPharmacyOrders_ButCannotCreate()
    {
        var manager = await ManagerAsync(); // AP-01, like the seeded pharmacist
        var pharmacist = await factory.GetAuthenticatedClientAsync(
            CustomWebApplicationFactory<Program>.EmployeeEmail,
            CustomWebApplicationFactory<Program>.EmployeePassword);
        var (supplierId, m) = await PickSupplierAndMedicationsAsync(manager, medicationCount: 1);
        var id = await CreateDraftAsync(manager, supplierId, (m[0], 1));

        // Polica (#13): the pharmacist reads the orders of their own pharmacy (to receive goods against them)...
        Assert.Equal(HttpStatusCode.OK, (await pharmacist.GetAsync($"{Url}/{id}")).StatusCode);
        var list = await pharmacist.GetFromJsonAsync<PageResultDto<ListPurchaseOrdersQueryDto>>($"{Url}?paging.pageSize=1000");
        Assert.Contains(list!.Items, x => x.Id == id);

        // ...but creating, editing, sending and cancelling stay with the manager ("Manager" policy).
        Assert.Equal(HttpStatusCode.Forbidden,
            (await pharmacist.PostAsJsonAsync(Url, OrderBody(supplierId, NextWeek, null, (m[0], 1)))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await pharmacist.PostAsync($"{Url}/{id}/send", null)).StatusCode);
    }

    // === Deferred rule from #9 ===

    [Fact]
    public async Task SupplierDeactivation_IsBlockedWhileAnOrderIsSent()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var manager = await ManagerAsync();
        var (_, m) = await PickSupplierAndMedicationsAsync(manager, medicationCount: 1);
        var supplierId = await CreateSupplierAsync(admin);

        var id = await CreateDraftAsync(manager, supplierId, (m[0], 5));

        // A draft does not block deactivation; send it first.
        await manager.PostAsync($"{Url}/{id}/send", null);

        // Sent order → 409 (goods are still expected from this supplier).
        Assert.Equal(HttpStatusCode.Conflict,
            (await admin.PostAsync($"api/suppliers/{supplierId}/deactivate", null)).StatusCode);

        // Once the order is cancelled, the supplier can be deactivated.
        await manager.PostAsync($"{Url}/{id}/cancel", null);
        Assert.Equal(HttpStatusCode.NoContent,
            (await admin.PostAsync($"api/suppliers/{supplierId}/deactivate", null)).StatusCode);
    }

    // === Helpers ===

    /// <summary>The seeded manager (AP-01).</summary>
    private Task<HttpClient> ManagerAsync() => factory.GetAuthenticatedClientAsync(
        CustomWebApplicationFactory<Program>.ManagerEmail,
        CustomWebApplicationFactory<Program>.ManagerPassword);

    /// <summary>
    /// JSON body of POST/PUT api/purchase-orders. ExpectedAt is a DateOnly, which System.Text.Json writes as
    /// "yyyy-MM-dd", the same format the Angular form sends.
    /// </summary>
    private static object OrderBody(int supplierId, DateOnly expectedAt, string? note, params (int MedicationId, int Quantity)[] lines) => new
    {
        supplierId,
        expectedAt,
        note,
        items = lines.Select(x => new { medicationId = x.MedicationId, orderedQuantity = x.Quantity }).ToList()
    };

    /// <summary>Creates a draft and returns its Id (asserts 201).</summary>
    private static async Task<int> CreateDraftAsync(HttpClient manager, int supplierId, params (int, int)[] lines)
    {
        var response = await manager.PostAsJsonAsync(Url, OrderBody(supplierId, NextWeek, null, lines));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;
    }

    private static async Task<GetPurchaseOrderByIdQueryDto> GetAsync(HttpClient client, int id) =>
        (await client.GetFromJsonAsync<GetPurchaseOrderByIdQueryDto>($"{Url}/{id}"))!;

    /// <summary>
    /// An active supplier (lookup) and <paramref name="medicationCount"/> different active medications (catalog list),
    /// read through the API, because other tests may have deactivated some seeded rows.
    /// </summary>
    private static async Task<(int SupplierId, List<int> MedicationIds)> PickSupplierAndMedicationsAsync(
        HttpClient manager, int medicationCount)
    {
        var suppliers = await manager.GetFromJsonAsync<List<SupplierLookupQueryDto>>("api/suppliers/lookup");
        var medications = await manager.GetFromJsonAsync<PageResultDto<ListMedicationsQueryDto>>(
            "api/medications?isActive=true&paging.pageSize=50");

        return (suppliers!.First().Id, medications!.Items.Take(medicationCount).Select(x => x.Id).ToList());
    }

    /// <summary>A new active supplier with a unique JIB ("8" + 12 random digits), for tests that deactivate it.</summary>
    private static async Task<int> CreateSupplierAsync(HttpClient admin)
    {
        var response = await admin.PostAsJsonAsync("api/suppliers", new
        {
            name = "Dobavljač Narudžbe d.o.o.",
            taxNumber = "8" + Random.Shared.NextInt64(0, 1_000_000_000_000).ToString("D12"),
            email = "narudzbe@test.local",
            phone = "+387 33 111 222",
            address = "Titova 1",
            cityId = 1 // Sarajevo (StaticDataSeeder.SeedCities)
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;
    }

    /// <summary>
    /// A new pharmacy with its own new manager, logged in. Used for "manager of pharmacy B" (the seeded manager is A).
    /// </summary>
    private async Task<HttpClient> NewManagerInNewPharmacyAsync(HttpClient admin)
    {
        var code = $"P{Guid.NewGuid():N}"[..9].ToUpperInvariant();
        var pharmacy = await admin.PostAsJsonAsync("api/pharmacies", new
        {
            name = "Apoteka Druga",
            code,
            address = "Titova 2",
            phone = "+387 33 111 333",
            cityId = 1
        });
        pharmacy.EnsureSuccessStatusCode();
        var pharmacyId = (await pharmacy.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;

        var email = $"m{Guid.NewGuid():N}@polica.local";
        var employee = await admin.PostAsJsonAsync("api/employees", new
        {
            firstname = "Druga",
            lastname = "Voditeljica",
            email,
            role = UserRole.Manager, // sent as the number 2
            pharmacyId,
            password = Password
        });
        employee.EnsureSuccessStatusCode();

        return await factory.GetAuthenticatedClientAsync(email, Password);
    }

    /// <summary>400 "validation.error" with exactly one field error, on <paramref name="field"/> (camelCase).</summary>
    private static async Task AssertSingleFieldErrorAsync(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorDto>();
        Assert.Equal(field, Assert.Single(error!.Errors!).Field);
    }
}
