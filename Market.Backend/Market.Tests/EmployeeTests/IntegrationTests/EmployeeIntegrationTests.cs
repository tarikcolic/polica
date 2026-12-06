using Market.Application.Modules.Auth.Queries.GetMe;
using Market.Application.Modules.Employees.Queries.GetById;
using Market.Application.Modules.Pharmacies.Queries.List;
using Market.Application.Modules.Pharmacies.Queries.Lookup;
using Market.Domain.Entities.Identity;
using Market.Shared.Dtos;
using System.Net;
using System.Net.Http.Json;

namespace Market.Tests.EmployeeTests.IntegrationTests;

/// <summary>
/// Polica (#8): employees (the starter's users extended with a pharmacy) and the pharmacy scoping, through the real
/// HTTP pipeline (routing, JWT with its "ver" check, the "Admin" policy, MediatR, validators, handlers,
/// MarketExceptionHandler) on the InMemory test database.
/// </summary>
/// <remarks>
/// The seeded data exists in the test database: the users from DynamicDataSeeder (the demo manager and pharmacist
/// are in AP-01 since #8) and the demo pharmacies AP-01 to AP-03.
/// The tests share one database (IntegrationTestCollection), so every test creates its own users with unique emails
/// and, where it needs a manager, its own pharmacy; seeded users are only read, never changed.
/// The InMemory database does not enforce unique indexes or foreign keys, so these tests prove the HANDLER checks;
/// the indexes are the last guard on SQL Server only.
/// </remarks>
[Collection(IntegrationTestCollection.Name)]
public class EmployeeIntegrationTests(CustomWebApplicationFactory<Program> factory)
{
    private const string Url = "api/employees";
    private const string PharmaciesUrl = "api/pharmacies";
    private const string Password = "Lozinka123";

    /// <summary>Body of "201 Created" (CreatedAtAction(..., new { id })).</summary>
    private sealed record CreatedResponse(int Id);

    /// <summary>A unique, lowercase email, so no two tests (or runs) collide.</summary>
    private static string NewEmail() => $"t{Guid.NewGuid():N}@polica.local";

    // === Role and pharmacy rules ===

    [Fact]
    public async Task Create_ManagerWithoutPharmacy_Returns400WithFieldErrorOnPharmacyId()
    {
        var admin = await factory.GetAuthenticatedClientAsync();

        var response = await admin.PostAsJsonAsync(Url, EmployeeBody(NewEmail(), UserRole.Manager, pharmacyId: null));

        // EmployeeFieldsValidator: a manager needs a pharmacy. A field error, so the form shows it under the field.
        await AssertSingleFieldErrorAsync(response, "pharmacyId");
    }

    [Fact]
    public async Task Create_AdministratorWithPharmacy_Returns400WithFieldErrorOnPharmacyId()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var ap01 = await GetPharmacyIdAsync(admin, "AP-01");

        var response = await admin.PostAsJsonAsync(Url, EmployeeBody(NewEmail(), UserRole.Administrator, ap01));

        // The administrator works across the whole chain, so PharmacyId must be null.
        await AssertSingleFieldErrorAsync(response, "pharmacyId");
    }

    [Fact]
    public async Task Create_PharmacistInActivePharmacy_ThenGetByIdReturnsRoleAndPharmacy()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var ap01 = await GetPharmacyIdAsync(admin, "AP-01");
        var email = NewEmail();

        // Capital letters and spaces: the handler stores the email trimmed and in lowercase.
        var create = await admin.PostAsJsonAsync(Url,
            EmployeeBody($"  {email.ToUpperInvariant()}  ", UserRole.Pharmacist, ap01));

        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var id = (await create.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;

        var employee = await admin.GetFromJsonAsync<GetEmployeeByIdQueryDto>($"{Url}/{id}");
        Assert.Equal(email, employee!.Email);
        Assert.Equal(UserRole.Pharmacist, employee.Role);
        Assert.Equal(ap01, employee.PharmacyId);
        Assert.True(employee.IsActive); // a new account is active
    }

    [Fact]
    public async Task Create_DuplicateEmailInOtherLetterCase_Returns400WithFieldErrorOnEmail()
    {
        var admin = await factory.GetAuthenticatedClientAsync();

        // admin@polica.local is seeded; the uniqueness check ignores letter case.
        var response = await admin.PostAsJsonAsync(Url,
            EmployeeBody("ADMIN@polica.local", UserRole.Administrator, pharmacyId: null));

        await AssertSingleFieldErrorAsync(response, "email");
    }

    [Fact]
    public async Task OneActiveManagerPerPharmacy_SecondIsRejected_PharmacyListShowsTheManager()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var (pharmacyId, code) = await CreatePharmacyAsync(admin);

        // First manager: accepted, and the pharmacy list (#7) now shows their name (derived, no ManagerId column).
        var first = await admin.PostAsJsonAsync(Url,
            EmployeeBody(NewEmail(), UserRole.Manager, pharmacyId, firstname: "Prva", lastname: "Voditeljica"));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var firstId = (await first.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;

        var page = await admin.GetFromJsonAsync<PageResultDto<ListPharmaciesQueryDto>>($"{PharmaciesUrl}?search={code}");
        Assert.Equal("Prva Voditeljica", Assert.Single(page!.Items).ManagerName);

        // Second ACTIVE manager for the same pharmacy: rejected with a field error on the pharmacy.
        var second = await admin.PostAsJsonAsync(Url, EmployeeBody(NewEmail(), UserRole.Manager, pharmacyId));
        await AssertSingleFieldErrorAsync(second, "pharmacyId");

        // Once the first manager is deactivated, the pharmacy may get a new one...
        await admin.PostAsync($"{Url}/{firstId}/deactivate", content: null);
        var third = await admin.PostAsJsonAsync(Url, EmployeeBody(NewEmail(), UserRole.Manager, pharmacyId));
        Assert.Equal(HttpStatusCode.Created, third.StatusCode);

        // ...and activating the first one again would make two active managers → 409 (business rule).
        var activate = await admin.PostAsync($"{Url}/{firstId}/activate", content: null);
        Assert.Equal(HttpStatusCode.Conflict, activate.StatusCode);
    }

    // === Authorization ===

    [Fact]
    public async Task List_AsPharmacist_Returns403()
    {
        // The seeded pharmacist: logged in, but without the is_admin claim.
        var pharmacist = await factory.GetAuthenticatedClientAsync(
            CustomWebApplicationFactory<Program>.EmployeeEmail,
            CustomWebApplicationFactory<Program>.EmployeePassword);

        var response = await pharmacist.GetAsync(Url);

        // Stopped by [Authorize(Policy = PolicyNames.Admin)] on EmployeesController before any handler runs.
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Deactivate_OwnAccount_Returns409()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var me = await admin.GetFromJsonAsync<GetMeQueryDto>("api/auth/me");

        var response = await admin.PostAsync($"{Url}/{me!.Id}/deactivate", content: null);

        // MarketBusinessRuleException → 409; the admin stays active (and logged in).
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var stillMe = await admin.GetAsync("api/auth/me");
        Assert.Equal(HttpStatusCode.OK, stillMe.StatusCode);
    }

    // === Pharmacy scoping (IAppCurrentUser.GetPharmacyIdAsync) ===

    [Fact]
    public async Task GetPharmacy_AsManager_OwnPharmacyIs200_OtherPharmacyIs403()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var ap01 = await GetPharmacyIdAsync(admin, "AP-01");
        var ap02 = await GetPharmacyIdAsync(admin, "AP-02");

        // The seeded manager works in AP-01 (DynamicDataSeeder).
        var manager = await factory.GetAuthenticatedClientAsync(
            CustomWebApplicationFactory<Program>.ManagerEmail,
            CustomWebApplicationFactory<Program>.ManagerPassword);

        Assert.Equal(HttpStatusCode.OK, (await manager.GetAsync($"{PharmaciesUrl}/{ap01}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync($"{PharmaciesUrl}/{ap02}")).StatusCode);
    }

    [Fact]
    public async Task MovePharmacist_ToAnotherPharmacy_ScopeChangesOnTheNextRequestWithTheSameToken()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var ap01 = await GetPharmacyIdAsync(admin, "AP-01");
        var ap02 = await GetPharmacyIdAsync(admin, "AP-02");
        var email = NewEmail();

        var create = await admin.PostAsJsonAsync(Url, EmployeeBody(email, UserRole.Pharmacist, ap01));
        var id = (await create.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;

        // The pharmacist logs in once; this client keeps the SAME access token for the whole test.
        var pharmacist = await factory.GetAuthenticatedClientAsync(email, Password);
        Assert.Equal(HttpStatusCode.OK, (await pharmacist.GetAsync($"{PharmaciesUrl}/{ap01}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await pharmacist.GetAsync($"{PharmaciesUrl}/{ap02}")).StatusCode);

        // The administrator moves them to AP-02 (same role, so the token is not invalidated).
        var move = await admin.PutAsJsonAsync($"{Url}/{id}",
            EmployeeBody(email, UserRole.Pharmacist, ap02, includePassword: false));
        Assert.Equal(HttpStatusCode.NoContent, move.StatusCode);

        // Same token, next request: PharmacyId is read from the database, not from the JWT, so the scope already
        // follows the move.
        Assert.Equal(HttpStatusCode.OK, (await pharmacist.GetAsync($"{PharmaciesUrl}/{ap02}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await pharmacist.GetAsync($"{PharmaciesUrl}/{ap01}")).StatusCode);
    }

    [Fact]
    public async Task ChangeRole_RejectsTheOldAccessToken()
    {
        var admin = await factory.GetAuthenticatedClientAsync();
        var (pharmacyId, _) = await CreatePharmacyAsync(admin); // own pharmacy: no other manager can be in the way
        var email = NewEmail();

        var create = await admin.PostAsJsonAsync(Url, EmployeeBody(email, UserRole.Pharmacist, pharmacyId));
        var id = (await create.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;
        var employee = await factory.GetAuthenticatedClientAsync(email, Password);
        Assert.Equal(HttpStatusCode.OK, (await employee.GetAsync("api/auth/me")).StatusCode);

        // Pharmacist → manager. The role IS in the JWT, so the handler increments TokenVersion...
        var promote = await admin.PutAsJsonAsync($"{Url}/{id}",
            EmployeeBody(email, UserRole.Manager, pharmacyId, includePassword: false));
        Assert.Equal(HttpStatusCode.NoContent, promote.StatusCode);

        // ...and the old access token (with is_manager = false) is rejected. In the browser, authInterceptor then
        // refreshes the token, and the new one carries the manager role.
        Assert.Equal(HttpStatusCode.Unauthorized, (await employee.GetAsync("api/auth/me")).StatusCode);
    }

    // === Helpers ===

    /// <summary>JSON body for POST (with the initial password) or PUT (without it) api/employees.</summary>
    private static object EmployeeBody(
        string email,
        UserRole role,
        int? pharmacyId,
        string firstname = "Test",
        string lastname = "Zaposleni",
        bool includePassword = true)
    {
        // The role is sent as a number (1, 2, 3), as the Angular app does: the API has no string enum converter.
        // (object): the two anonymous types differ, so the ternary needs a common type.
        return includePassword
            ? (object)new { firstname, lastname, email, role, pharmacyId, password = Password }
            : new { firstname, lastname, email, role, pharmacyId };
    }

    /// <summary>Id of a seeded pharmacy, from the lookup (Ids are not hard-coded: other tests add pharmacies too).</summary>
    private static async Task<int> GetPharmacyIdAsync(HttpClient admin, string code)
    {
        var lookup = await admin.GetFromJsonAsync<List<PharmacyLookupQueryDto>>($"{PharmaciesUrl}/lookup");
        return lookup!.Single(x => x.Code == code).Id;
    }

    /// <summary>A new active pharmacy with a unique code ("T" + 8 hex characters), for tests that need a manager.</summary>
    private static async Task<(int Id, string Code)> CreatePharmacyAsync(HttpClient admin)
    {
        var code = $"T{Guid.NewGuid():N}"[..9].ToUpperInvariant();
        var response = await admin.PostAsJsonAsync(PharmaciesUrl, new
        {
            name = "Apoteka Test",
            code,
            address = "Titova 1",
            phone = "+387 33 111 222",
            cityId = 1 // Sarajevo (StaticDataSeeder.SeedCities)
        });
        response.EnsureSuccessStatusCode();
        return ((await response.Content.ReadFromJsonAsync<CreatedResponse>())!.Id, code);
    }

    /// <summary>400 "validation.error" with exactly one field error, on <paramref name="field"/> (camelCase).</summary>
    private static async Task AssertSingleFieldErrorAsync(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorDto>();
        Assert.Equal(field, Assert.Single(error!.Errors!).Field);
    }

    /// <summary>
    /// Only the part of the paged response these tests read. PageResult itself has "required" members, which
    /// System.Text.Json would also accept, but a small record keeps the test independent of its other fields.
    /// </summary>
    private sealed record PageResultDto<T>(List<T> Items);
}
