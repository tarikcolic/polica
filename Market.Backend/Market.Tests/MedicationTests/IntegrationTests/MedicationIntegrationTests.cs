using Market.Application.Modules.CodeLists.Manufacturers.Queries.Lookup;
using Market.Application.Modules.Medications.Queries.GetById;
using Market.Application.Modules.Medications.Queries.List;
using Market.Application.Modules.Medications.Queries.Search;
using Market.Shared.Dtos;
using System.Net;
using System.Net.Http.Json;

namespace Market.Tests.MedicationTests.IntegrationTests;

/// <summary>
/// Polica (#10): the medication catalog and the code list in-use checks, through the real HTTP pipeline (routing, JWT,
/// the "Admin" policy, MediatR, validators, handlers, MarketExceptionHandler) on the InMemory test database.
/// </summary>
/// <remarks>
/// The seeded data exists in the test database: dosage forms 1-5 (StaticDataSeeder), the demo manufacturers and the
/// ten demo medications (DynamicDataSeeder), three of them in the ATC group N02.
/// The tests share one database (IntegrationTestCollection), so every test creates medications with a unique name,
/// and never deletes a seeded manufacturer or dosage form.
/// </remarks>
[Collection(IntegrationTestCollection.Name)]
public class MedicationIntegrationTests(CustomWebApplicationFactory<Program> factory)
{
    private const string Url = "api/medications";

    /// <summary>Dosage form Id 1 = Tableta (StaticDataSeeder.SeedDosageForms).</summary>
    private const int TabletaId = 1;

    /// <summary>Body of "201 Created" (CreatedAtAction(..., new { id })).</summary>
    private sealed record CreatedResponse(int Id);

    /// <summary>Only the part of the paged response these tests read.</summary>
    private sealed record PageDto<T>(List<T> Items, int TotalItems);

    /// <summary>A medication name no other test uses (letters only, so it cannot accidentally look like an ATC code).</summary>
    private static string NewName() => "Testlijek " + new string(Guid.NewGuid().ToString("N")
        .Select(c => (char)('a' + c % 26)).Take(10).ToArray());

    private static object MedicationBody(
        string name,
        int manufacturerId,
        string atcCode = "N02BE01",
        string strength = "500 mg",
        int packSize = 20,
        bool isPrescriptionOnly = false,
        int dosageFormId = TabletaId) => new
    {
        name,
        atcCode,
        strength,
        packSize,
        isPrescriptionOnly,
        minStockLevel = 5,
        manufacturerId,
        dosageFormId
    };

    // === Create and validation ===

    [Fact]
    public async Task Create_AsAdmin_StoresAtcInUppercase_ThenGetByIdReturnsIt()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var manufacturerId = await AnyManufacturerIdAsync(admin);
        var name = NewName();

        // lowercase ATC with spaces around it: MedicationRuleChecks.NormalizeAtcCode → "N02BE01"
        var create = await admin.PostAsJsonAsync(Url, MedicationBody(name, manufacturerId, atcCode: " n02be01 "));

        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var id = (await create.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;

        var medication = await admin.GetFromJsonAsync<GetMedicationByIdQueryDto>($"{Url}/{id}");
        Assert.Equal("N02BE01", medication!.AtcCode);
        Assert.Equal(name, medication.Name);
        Assert.Equal("Tableta", medication.DosageFormName);
        Assert.True(medication.IsActive); // a new medication is active
    }

    [Theory]
    [InlineData("N2BE01")]   // one digit missing
    [InlineData("N02BE1")]   // too short
    [InlineData("002BE01")]  // starts with a digit
    [InlineData("N02B301")]  // a digit where a letter belongs
    [InlineData("N02BE01X")] // too long
    public async Task Create_InvalidAtcCode_Returns400WithFieldErrorOnAtcCode(string atcCode)
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var manufacturerId = await AnyManufacturerIdAsync(admin);

        var response = await admin.PostAsJsonAsync(Url, MedicationBody(NewName(), manufacturerId, atcCode: atcCode));

        await AssertSingleFieldErrorAsync(response, "atcCode");
    }

    [Fact]
    public async Task Create_SameNameStrengthPackAndManufacturer_InOtherLetterCase_Returns400OnName()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var manufacturerId = await AnyManufacturerIdAsync(admin);
        var name = NewName();
        await admin.PostAsJsonAsync(Url, MedicationBody(name, manufacturerId));

        // Same business key, the name in capitals and the strength in other case: still the same medication.
        var duplicate = await admin.PostAsJsonAsync(Url,
            MedicationBody(name.ToUpperInvariant(), manufacturerId, strength: "500 MG"));
        await AssertSingleFieldErrorAsync(duplicate, "name");

        // A different pack size is a different medication.
        var otherPack = await admin.PostAsJsonAsync(Url, MedicationBody(name, manufacturerId, packSize: 10));
        Assert.Equal(HttpStatusCode.Created, otherPack.StatusCode);
    }

    // === Search, filters, sorting ===

    [Fact]
    public async Task List_SearchMatchesNamePartAndAtcPrefix_ButNotTheMiddleOfAnAtcCode()
    {
        var admin = await factory.GetAuthenticatedClientAsync();

        // Part of a name, in other letter case.
        var byName = await ListAsync(admin, "search=PARACET");
        Assert.NotEmpty(byName.Items);
        Assert.All(byName.Items, x => Assert.Contains("paracet", x.Name.ToLower()));

        // ATC prefix: the seeded N02 analgesics (paracetamol, acetylsalicylic acid).
        var byAtc = await ListAsync(admin, "search=n02");
        Assert.Contains(byAtc.Items, x => x.Name == "Acetilsalicilna kiselina");
        Assert.All(byAtc.Items, x => Assert.True(x.AtcCode.StartsWith("N02") || x.Name.ToLower().Contains("n02")));

        // "02B" is in the middle of N02BE01 / N02BA01: starts-with does not match it.
        var middle = await ListAsync(admin, "search=02B");
        Assert.DoesNotContain(middle.Items, x => x.AtcCode.StartsWith("N02"));
    }

    [Fact]
    public async Task List_PrescriptionFilter_AndSortByAtcDescending()
    {
        var admin = await factory.GetAuthenticatedClientAsync();

        var rx = await ListAsync(admin, "prescriptionOnly=true");
        Assert.NotEmpty(rx.Items);
        Assert.All(rx.Items, x => Assert.True(x.IsPrescriptionOnly));

        var sorted = await ListAsync(admin, "sortBy=AtcCode&sortDescending=true");
        var codes = sorted.Items.Select(x => x.AtcCode).ToList();
        Assert.Equal(codes.OrderByDescending(x => x, StringComparer.Ordinal).ToList(), codes);
    }

    [Fact]
    public async Task Deactivate_HidesMedicationFromAutocomplete_ButNotFromTheCatalog()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var name = NewName();
        var create = await admin.PostAsJsonAsync(Url, MedicationBody(name, await AnyManufacturerIdAsync(admin)));
        var id = (await create.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;

        var before = await admin.GetFromJsonAsync<List<MedicationSearchResultDto>>($"{Url}/search?q={name}");
        Assert.Contains(before!, x => x.Id == id);

        await admin.PostAsync($"{Url}/{id}/deactivate", content: null);

        // Not offered for new purchase order lines / dispensing any more...
        var after = await admin.GetFromJsonAsync<List<MedicationSearchResultDto>>($"{Url}/search?q={name}");
        Assert.DoesNotContain(after!, x => x.Id == id);

        // ...but still in the catalog, as inactive.
        var inactive = await ListAsync(admin, $"search={name}&isActive=false");
        Assert.Contains(inactive.Items, x => x.Id == id);
    }

    [Fact]
    public async Task Pharmacist_CanReadAndSearch_ButNotCreate()
    {
        var pharmacist = await factory.GetAuthenticatedClientAsync(
            CustomWebApplicationFactory<Program>.EmployeeEmail,
            CustomWebApplicationFactory<Program>.EmployeePassword);

        // "All roles read" (issue #10).
        Assert.Equal(HttpStatusCode.OK, (await pharmacist.GetAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await pharmacist.GetAsync($"{Url}/search?q=par")).StatusCode);

        // "Administrator writes": stopped by the "Admin" policy before the handler runs.
        var create = await pharmacist.PostAsJsonAsync(Url, MedicationBody(NewName(), manufacturerId: 1));
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
    }

    [Fact]
    public async Task Search_WithoutText_Returns400()
    {
        var admin = await factory.GetAuthenticatedClientAsync();

        var response = await admin.GetAsync($"{Url}/search?q=");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // === Code list in-use checks (#6, added in #10) ===

    [Fact]
    public async Task DeleteManufacturer_UsedByAMedication_Returns409_UnusedOneIsDeleted()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var used = await CreateCodeListItemAsync(admin, "api/manufacturers");
        var unused = await CreateCodeListItemAsync(admin, "api/manufacturers");
        await admin.PostAsJsonAsync(Url, MedicationBody(NewName(), used));

        // A soft delete is an UPDATE, so the FK cannot stop it: the handler counts the medications (409 = conflict
        // with the current data, a readable message for the snackbar).
        var blocked = await admin.DeleteAsync($"api/manufacturers/{used}");
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        var error = await blocked.Content.ReadFromJsonAsync<ErrorDto>();
        Assert.Contains("koristi", error!.Message);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"api/manufacturers/{unused}")).StatusCode);
    }

    [Fact]
    public async Task DeleteDosageForm_UsedByAMedication_Returns409()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        // A NEW dosage form, never a seeded one: if the rule were broken, deleting "Tableta" would break other tests.
        var dosageFormId = await CreateCodeListItemAsync(admin, "api/dosage-forms");
        await admin.PostAsJsonAsync(Url,
            MedicationBody(NewName(), await AnyManufacturerIdAsync(admin), dosageFormId: dosageFormId));

        var response = await admin.DeleteAsync($"api/dosage-forms/{dosageFormId}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    // === Helpers ===

    private static async Task<PageDto<ListMedicationsQueryDto>> ListAsync(HttpClient client, string query)
    {
        // pageSize 100: every seeded and test medication fits on one page
        return (await client.GetFromJsonAsync<PageDto<ListMedicationsQueryDto>>(
            $"{Url}?{query}&paging.pageSize=100"))!;
    }

    private static async Task<int> AnyManufacturerIdAsync(HttpClient admin)
    {
        var lookup = await admin.GetFromJsonAsync<List<ManufacturerLookupQueryDto>>("api/manufacturers/lookup");
        return lookup!.First(x => x.Name == "Bosnalijek").Id;
    }

    /// <summary>Creates a manufacturer or dosage form with a unique name (max 50 characters) and returns its Id.</summary>
    private static async Task<int> CreateCodeListItemAsync(HttpClient admin, string url)
    {
        var response = await admin.PostAsJsonAsync(url, new { name = $"T{Guid.NewGuid():N}"[..20] });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;
    }

    private static async Task AssertSingleFieldErrorAsync(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorDto>();
        Assert.Equal(field, Assert.Single(error!.Errors!).Field);
    }
}
