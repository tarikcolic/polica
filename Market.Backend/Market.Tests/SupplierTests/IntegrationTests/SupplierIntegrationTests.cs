using Market.Application.Modules.Suppliers.Queries.GetById;
using Market.Application.Modules.Suppliers.Queries.Lookup;
using Market.Application.Modules.Suppliers.Queries.TaxNumberAvailability;
using Market.Shared.Dtos;
using System.Net;
using System.Net.Http.Json;

namespace Market.Tests.SupplierTests.IntegrationTests;

/// <summary>
/// Polica (#9): the supplier registry through the real HTTP pipeline (routing, JWT, the "Admin" and "AdminOrManager"
/// policies, MediatR, validators, handlers, MarketExceptionHandler) on the InMemory test database.
/// </summary>
/// <remarks>
/// The demo suppliers from DynamicDataSeeder exist in the test database (e.g. JIB 4200000000012).
/// The tests share one database (IntegrationTestCollection), so every new supplier gets a unique JIB.
/// The InMemory database does not enforce the unique index, so these tests prove the HANDLER check, which is exactly
/// the "API rejects a duplicate JIB even if the frontend check is bypassed" acceptance criterion.
/// </remarks>
[Collection(IntegrationTestCollection.Name)]
public class SupplierIntegrationTests(CustomWebApplicationFactory<Program> factory)
{
    private const string Url = "api/suppliers";

    /// <summary>JIB of the first demo supplier (DynamicDataSeeder.SeedSuppliersAsync).</summary>
    private const string SeededTaxNumber = "4200000000012";

    /// <summary>City Id 1 = Sarajevo (StaticDataSeeder.SeedCities).</summary>
    private const int SarajevoCityId = 1;

    /// <summary>Body of "201 Created" (CreatedAtAction(..., new { id })).</summary>
    private sealed record CreatedResponse(int Id);

    /// <summary>
    /// A JIB no other test uses: "9" + 12 random digits = 13 digits. (The seeded ones start with 42.)
    /// </summary>
    private static string NewTaxNumber() => "9" + Random.Shared.NextInt64(0, 1_000_000_000_000).ToString("D12");

    private static object SupplierBody(string taxNumber, string name = "Dobavljač Test d.o.o.") => new
    {
        name,
        taxNumber,
        email = "test@dobavljac.local",
        phone = "+387 33 111 222",
        address = "Titova 1",
        cityId = SarajevoCityId
    };

    [Fact]
    public async Task Create_AsAdmin_ThenGetByIdReturnsIt()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var taxNumber = NewTaxNumber();

        var create = await admin.PostAsJsonAsync(Url, SupplierBody(taxNumber, name: "  Novi Dobavljač d.o.o.  "));

        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var id = (await create.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;

        var supplier = await admin.GetFromJsonAsync<GetSupplierByIdQueryDto>($"{Url}/{id}");
        Assert.Equal("Novi Dobavljač d.o.o.", supplier!.Name); // trimmed by the handler
        Assert.Equal(taxNumber, supplier.TaxNumber);
        Assert.Equal("Sarajevo", supplier.CityName);
        Assert.True(supplier.IsActive); // a new supplier is active
    }

    [Fact]
    public async Task Create_DuplicateTaxNumber_Returns400WithFieldErrorOnTaxNumber()
    {
        var admin = await factory.GetAuthenticatedClientAsync();

        // Straight to the API, without the form's async check: the handler must still reject the seeded JIB.
        var response = await admin.PostAsJsonAsync(Url, SupplierBody(SeededTaxNumber));

        await AssertSingleFieldErrorAsync(response, "taxNumber");
    }

    [Theory]
    [InlineData("42000000000AB")] // letters
    [InlineData("420000000001")]  // 12 digits
    [InlineData("42000000000123")] // 14 digits
    [InlineData("4200000 000012")] // a space
    public async Task Create_MalformedTaxNumber_Returns400WithFieldErrorOnTaxNumber(string taxNumber)
    {
        var admin = await factory.GetAuthenticatedClientAsync();

        var response = await admin.PostAsJsonAsync(Url, SupplierBody(taxNumber));

        // SupplierFieldsValidator: exactly 13 digits.
        await AssertSingleFieldErrorAsync(response, "taxNumber");
    }

    [Fact]
    public async Task Update_KeepingItsOwnTaxNumber_IsNotADuplicate_ButAnotherSuppliersIs()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var taxNumber = NewTaxNumber();
        var create = await admin.PostAsJsonAsync(Url, SupplierBody(taxNumber));
        var id = (await create.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;

        // Same JIB, new name: the supplier is excluded from the uniqueness check, so it is not its own duplicate.
        var rename = await admin.PutAsJsonAsync($"{Url}/{id}", SupplierBody(taxNumber, name: "Preimenovan d.o.o."));
        Assert.Equal(HttpStatusCode.NoContent, rename.StatusCode);

        // Another supplier's JIB: rejected.
        var steal = await admin.PutAsJsonAsync($"{Url}/{id}", SupplierBody(SeededTaxNumber));
        await AssertSingleFieldErrorAsync(steal, "taxNumber");
    }

    [Fact]
    public async Task TaxNumberAvailable_TakenFreeAndExcluded()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var taxNumber = NewTaxNumber();
        var create = await admin.PostAsJsonAsync(Url, SupplierBody(taxNumber));
        var id = (await create.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;

        // Taken by the new supplier → not available (what the create form sees).
        Assert.False((await CheckAsync(admin, $"value={taxNumber}")).Available);

        // The same JIB while editing that supplier (excludeId) → available (what the edit form sees).
        Assert.True((await CheckAsync(admin, $"value={taxNumber}&excludeId={id}")).Available);

        // A JIB nobody has → available.
        Assert.True((await CheckAsync(admin, $"value={NewTaxNumber()}")).Available);

        // Not 13 digits → 400, not "available".
        var malformed = await admin.GetAsync($"{Url}/tax-number-available?value=123");
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
    }

    [Fact]
    public async Task Manager_CanReadButNotWrite_PharmacistCannotRead()
    {
        var manager = await factory.GetAuthenticatedClientAsync(
            CustomWebApplicationFactory<Program>.ManagerEmail,
            CustomWebApplicationFactory<Program>.ManagerPassword);
        var pharmacist = await factory.GetAuthenticatedClientAsync(
            CustomWebApplicationFactory<Program>.EmployeeEmail,
            CustomWebApplicationFactory<Program>.EmployeePassword);

        // "Administrator writes; manager reads" (issue #9): the manager needs suppliers for purchase orders (#12).
        Assert.Equal(HttpStatusCode.OK, (await manager.GetAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await manager.GetAsync($"{Url}/lookup")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await manager.PostAsJsonAsync(Url, SupplierBody(NewTaxNumber()))).StatusCode);

        // The "AdminOrManager" policy stops a pharmacist before any handler runs.
        Assert.Equal(HttpStatusCode.Forbidden, (await pharmacist.GetAsync(Url)).StatusCode);

        // Polica (#23): but the LOOKUP (id, name, JIB) answers the pharmacist too: the supplier filter of the purchase
        // order list, which a pharmacist opens to receive goods (#13), needs it (it was a 403 snackbar on that screen).
        Assert.Equal(HttpStatusCode.OK, (await pharmacist.GetAsync($"{Url}/lookup")).StatusCode);
    }

    [Fact]
    public async Task Deactivate_RemovesSupplierFromLookup_ActivateBringsItBack()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var create = await admin.PostAsJsonAsync(Url, SupplierBody(NewTaxNumber()));
        var id = (await create.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;

        // Deactivated → no longer offered in the purchase order form (GetSuppliersLookupQueryHandler).
        var deactivate = await admin.PostAsync($"{Url}/{id}/deactivate", content: null);
        Assert.Equal(HttpStatusCode.NoContent, deactivate.StatusCode);
        var lookup = await admin.GetFromJsonAsync<List<SupplierLookupQueryDto>>($"{Url}/lookup");
        Assert.DoesNotContain(lookup!, x => x.Id == id);

        await admin.PostAsync($"{Url}/{id}/activate", content: null);
        lookup = await admin.GetFromJsonAsync<List<SupplierLookupQueryDto>>($"{Url}/lookup");
        Assert.Contains(lookup!, x => x.Id == id);
    }

    // === Helpers ===

    private static async Task<CheckTaxNumberAvailabilityQueryDto> CheckAsync(HttpClient admin, string query)
    {
        var response = await admin.GetAsync($"{Url}/tax-number-available?{query}");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CheckTaxNumberAvailabilityQueryDto>())!;
    }

    /// <summary>400 "validation.error" with exactly one field error, on <paramref name="field"/> (camelCase).</summary>
    private static async Task AssertSingleFieldErrorAsync(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorDto>();
        Assert.Equal(field, Assert.Single(error!.Errors!).Field);
    }
}
