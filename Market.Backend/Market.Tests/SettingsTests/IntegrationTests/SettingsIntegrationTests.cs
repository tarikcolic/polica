using Market.Application.Modules.Settings.Common;
using Market.Shared.Dtos;
using System.Net;
using System.Net.Http.Json;

namespace Market.Tests.SettingsTests.IntegrationTests;

/// <summary>
/// Polica (#11): the application settings through the real HTTP pipeline (routing, JWT, the "Admin" policy, MediatR,
/// the validator, handlers, MarketExceptionHandler) on the InMemory test database.
/// </summary>
/// <remarks>
/// The settings row (Id = 1, defaults 90 / 30 / 180 / 30) comes from HasData, which EnsureCreated applies to the test
/// database. There is only ONE row, shared by every test, so a test that changes it restores the defaults in a
/// finally block. The tests of one collection run one after another (IntegrationTestCollection), so no other test sees
/// the changed values in between.
/// The InMemory database does not enforce CHECK constraints, so these tests prove the VALIDATOR rules.
/// </remarks>
[Collection(IntegrationTestCollection.Name)]
public class SettingsIntegrationTests(CustomWebApplicationFactory<Program> factory)
{
    private const string Url = "api/settings";

    /// <summary>The seeded defaults (AppSettingsEntity.Defaults), as a PUT body.</summary>
    private static object Defaults() => Body(first: 90, second: 30, minShelfLife: 180, lookback: 30);

    private static object Body(int first, int second, int minShelfLife, int lookback) => new
    {
        expiryAlertFirstThresholdDays = first,
        expiryAlertSecondThresholdDays = second,
        minShelfLifeOnReceiptDays = minShelfLife,
        transferSuggestionLookbackDays = lookback
    };

    [Fact]
    public async Task Get_AsPharmacist_ReturnsTheSeededDefaults()
    {
        // Every logged-in role may READ the settings (later forms of other roles need them).
        var pharmacist = await factory.GetAuthenticatedClientAsync(
            CustomWebApplicationFactory<Program>.EmployeeEmail,
            CustomWebApplicationFactory<Program>.EmployeePassword);

        var settings = await pharmacist.GetFromJsonAsync<AppSettingsDto>(Url);

        Assert.Equal(90, settings!.ExpiryAlertFirstThresholdDays);
        Assert.Equal(30, settings.ExpiryAlertSecondThresholdDays);
        Assert.Equal(180, settings.MinShelfLifeOnReceiptDays);
        Assert.Equal(30, settings.TransferSuggestionLookbackDays);
    }

    [Fact]
    public async Task Update_AsAdmin_IsSaved_AndTheNextGetReturnsIt()
    {
        var admin = await factory.GetAuthenticatedClientAsync();

        try
        {
            var put = await admin.PutAsJsonAsync(Url, Body(first: 120, second: 45, minShelfLife: 365, lookback: 60));
            Assert.Equal(HttpStatusCode.NoContent, put.StatusCode);

            // No cache: the very next read returns the new values.
            var settings = await admin.GetFromJsonAsync<AppSettingsDto>(Url);
            Assert.Equal(120, settings!.ExpiryAlertFirstThresholdDays);
            Assert.Equal(45, settings.ExpiryAlertSecondThresholdDays);
            Assert.Equal(365, settings.MinShelfLifeOnReceiptDays);
            Assert.Equal(60, settings.TransferSuggestionLookbackDays);
        }
        finally
        {
            // The one shared row goes back to the defaults for the other tests.
            await admin.PutAsJsonAsync(Url, Defaults());
        }
    }

    [Theory]
    [InlineData(30)] // equal to the first threshold
    [InlineData(45)] // above it
    public async Task Update_SecondThresholdNotBelowFirst_Returns400OnSecondThreshold(int second)
    {
        var admin = await factory.GetAuthenticatedClientAsync();

        var response = await admin.PutAsJsonAsync(Url, Body(first: 30, second: second, minShelfLife: 180, lookback: 30));

        await AssertSingleFieldErrorAsync(response, "expiryAlertSecondThresholdDays");
    }

    [Theory]
    [InlineData(0, 30, 180, 30, "expiryAlertFirstThresholdDays")]   // not > 0
    [InlineData(366, 30, 180, 30, "expiryAlertFirstThresholdDays")] // above 365
    [InlineData(90, 30, 1826, 30, "minShelfLifeOnReceiptDays")]     // above 1825
    [InlineData(90, 30, 180, 0, "transferSuggestionLookbackDays")]  // not > 0
    [InlineData(90, 30, 180, 366, "transferSuggestionLookbackDays")] // above 365
    public async Task Update_ValueOutOfRange_Returns400OnThatField(
        int first, int second, int minShelfLife, int lookback, string field)
    {
        var admin = await factory.GetAuthenticatedClientAsync();

        var response = await admin.PutAsJsonAsync(Url, Body(first, second, minShelfLife, lookback));

        await AssertSingleFieldErrorAsync(response, field);
    }

    [Fact]
    public async Task Update_AsManager_Returns403()
    {
        var manager = await factory.GetAuthenticatedClientAsync(
            CustomWebApplicationFactory<Program>.ManagerEmail,
            CustomWebApplicationFactory<Program>.ManagerPassword);

        var response = await manager.PutAsJsonAsync(Url, Defaults());

        // Stopped by [Authorize(Policy = PolicyNames.Admin)] before the handler runs.
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private static async Task AssertSingleFieldErrorAsync(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorDto>();
        Assert.Equal(field, Assert.Single(error!.Errors!).Field);
    }
}
