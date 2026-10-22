using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MortgageJourney.Api.Dtos;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class ScenarioConversionApiTests(DevelopmentApiFactory factory)
    : IClassFixture<DevelopmentApiFactory>
{
    [Fact]
    public async Task ConversionRequiresAuthentication()
    {
        using var client = factory.CreateClient();
        var scenario = await CreateScenario(client);

        using var response = await client.PostAsJsonAsync(
            "/api/applications/from-scenario",
            ConversionRequest(scenario.Id, scenario.Token));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ConversionMapsFinancialDataAndLoanPeriodWithoutInventingPersonalData()
    {
        using var guest = factory.CreateClient();
        var scenario = await CreateScenario(guest);
        using var client = await TestAuthentication.CreateClientAsUserAsync(factory, "test-user-a");

        using var converted = await client.PostAsJsonAsync(
            "/api/applications/from-scenario",
            ConversionRequest(scenario.Id, scenario.Token));

        Assert.Equal(HttpStatusCode.Created, converted.StatusCode);
        Assert.NotNull(converted.Headers.Location);
        using var result = await JsonDocument.ParseAsync(await converted.Content.ReadAsStreamAsync());
        var root = result.RootElement;
        Assert.Equal(25, root.GetProperty("loanPeriodYears").GetInt32());
        Assert.Equal(250000m, root.GetProperty("propertyInfo").GetProperty("propertyPrice").GetDecimal());
        Assert.Equal(50000m, root.GetProperty("propertyInfo").GetProperty("downPayment").GetDecimal());
        Assert.Equal(3500m, root.GetProperty("employmentInfo").GetProperty("monthlyNetIncome").GetDecimal());
        Assert.Equal(0m, root.GetProperty("employmentInfo").GetProperty("otherMonthlyIncome").GetDecimal());
        Assert.Equal(200m, root.GetProperty("financialInfo").GetProperty("existingLoanPayments").GetDecimal());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("personalInfo").GetProperty("firstName").ValueKind);
        Assert.Equal(JsonValueKind.Null, root.GetProperty("employmentInfo").GetProperty("employmentType").ValueKind);
        Assert.Equal("Draft", root.GetProperty("status").GetString());
        Assert.Empty(root.GetProperty("offers").EnumerateArray());

        var applicationId = root.GetProperty("id").GetGuid();
        using var stored = await client.GetAsync($"/api/applications/{applicationId}");
        Assert.Equal(HttpStatusCode.OK, stored.StatusCode);

        using var guestGet = await guest.GetAsync($"/api/scenarios/{scenario.Id}");
        Assert.Equal(HttpStatusCode.OK, guestGet.StatusCode);
        using var guestJson = await JsonDocument.ParseAsync(await guestGet.Content.ReadAsStreamAsync());
        Assert.Equal(250000m, guestJson.RootElement.GetProperty("propertyPrice").GetDecimal());
        Assert.False(guestJson.RootElement.TryGetProperty("conversionToken", out _));
    }

    [Fact]
    public async Task ConversionRejectsInvalidTokenAndUnknownScenario()
    {
        using var guest = factory.CreateClient();
        var scenario = await CreateScenario(guest);
        using var client = await TestAuthentication.CreateClientAsUserAsync(factory, "test-user-a");

        using var invalid = await client.PostAsJsonAsync(
            "/api/applications/from-scenario",
            ConversionRequest(scenario.Id, new string('x', 43)));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var invalidJson = await JsonDocument.ParseAsync(await invalid.Content.ReadAsStreamAsync());
        Assert.Equal("CONVERSION_TOKEN_INVALID", invalidJson.RootElement.GetProperty("code").GetString());

        using var missing = await client.PostAsJsonAsync(
            "/api/applications/from-scenario",
            ConversionRequest(Guid.NewGuid(), scenario.Token));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var missingJson = await JsonDocument.ParseAsync(await missing.Content.ReadAsStreamAsync());
        Assert.Equal("SCENARIO_NOT_FOUND", missingJson.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task ScenarioTokenIsSingleUseAcrossUsers()
    {
        using var guest = factory.CreateClient();
        var scenario = await CreateScenario(guest);
        using var userA = await TestAuthentication.CreateClientAsUserAsync(factory, "test-user-a");
        using var first = await userA.PostAsJsonAsync(
            "/api/applications/from-scenario",
            ConversionRequest(scenario.Id, scenario.Token));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        using var firstJson = await JsonDocument.ParseAsync(await first.Content.ReadAsStreamAsync());
        var applicationId = firstJson.RootElement.GetProperty("id").GetGuid();

        using var userB = await TestAuthentication.CreateClientAsUserAsync(factory, "test-user-b");
        using var replay = await userB.PostAsJsonAsync(
            "/api/applications/from-scenario",
            ConversionRequest(scenario.Id, scenario.Token));

        Assert.Equal(HttpStatusCode.Conflict, replay.StatusCode);
        using var replayJson = await JsonDocument.ParseAsync(await replay.Content.ReadAsStreamAsync());
        Assert.Equal("SCENARIO_ALREADY_CONVERTED", replayJson.RootElement.GetProperty("code").GetString());
        using var forbiddenRead = await userB.GetAsync($"/api/applications/{applicationId}");
        Assert.Equal(HttpStatusCode.NotFound, forbiddenRead.StatusCode);
    }

    [Fact]
    public async Task ConversionTokenRemainsValidAfterGuestScenarioUpdate()
    {
        using var guest = factory.CreateClient();
        var scenario = await CreateScenario(guest);
        using var update = await guest.PutAsJsonAsync(
            $"/api/scenarios/{scenario.Id}",
            ValidScenario() with { PropertyPrice = 300000m, DownPayment = 60000m });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        using var client = await TestAuthentication.CreateClientAsUserAsync(factory, "test-user-a");
        using var response = await client.PostAsJsonAsync(
            "/api/applications/from-scenario",
            ConversionRequest(scenario.Id, scenario.Token));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        Assert.Equal(
            300000m,
            json.RootElement.GetProperty("propertyInfo").GetProperty("propertyPrice").GetDecimal());
    }

    [Fact]
    public async Task ConcurrentConversionsCreateOnlyOneApplicationAndImportedTermDrivesOffers()
    {
        using var guest = factory.CreateClient();
        var scenario = await CreateScenario(guest);
        using var client = await TestAuthentication.CreateClientAsUserAsync(factory, "test-user-a");
        var body = ConversionRequest(scenario.Id, scenario.Token);

        var responses = await Task.WhenAll(
            client.PostAsJsonAsync("/api/applications/from-scenario", body),
            client.PostAsJsonAsync("/api/applications/from-scenario", body));
        try
        {
            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);

            using var created = responses.Single(response => response.StatusCode == HttpStatusCode.Created);
            using var createdJson = await JsonDocument.ParseAsync(await created.Content.ReadAsStreamAsync());
            var applicationId = createdJson.RootElement.GetProperty("id").GetGuid();

            using var personal = await client.PutAsJsonAsync(
                $"/api/applications/{applicationId}/personal-info",
                new PersonalInfoRequest
                {
                    FirstName = "Test",
                    LastName = "Borrower",
                    BirthDate = new DateOnly(1990, 1, 1),
                    Email = "test@example.com",
                    Phone = "55512345",
                    MaritalStatus = "single",
                    Dependants = 0
                });
            Assert.Equal(HttpStatusCode.OK, personal.StatusCode);
            using var employment = await client.PutAsJsonAsync(
                $"/api/applications/{applicationId}/employment",
                new EmploymentInfoRequest
                {
                    EmploymentType = "Employed",
                    MonthlyNetIncome = 3500m,
                    OtherMonthlyIncome = 0m
                });
            Assert.Equal(HttpStatusCode.OK, employment.StatusCode);
            using var financial = await client.PutAsJsonAsync(
                $"/api/applications/{applicationId}/financial-info",
                new FinancialInfoRequest
                {
                    ExistingLoanPayments = 200m,
                    CreditCardLimits = 0m
                });
            Assert.Equal(HttpStatusCode.OK, financial.StatusCode);
            using var property = await client.PutAsJsonAsync(
                $"/api/applications/{applicationId}/property",
                new PropertyInfoRequest
                {
                    PropertyType = "Apartment",
                    Location = "Tallinn",
                    PropertyPrice = 250000m,
                    DownPayment = 50000m
                });
            Assert.Equal(HttpStatusCode.OK, property.StatusCode);

            using var offers = await client.PostAsync(
                $"/api/applications/{applicationId}/offers",
                content: null);

            Assert.Equal(HttpStatusCode.OK, offers.StatusCode);
            using var offersJson = await JsonDocument.ParseAsync(await offers.Content.ReadAsStreamAsync());
            Assert.All(offersJson.RootElement.EnumerateArray(), offer =>
                Assert.Equal(25, offer.GetProperty("loanPeriodYears").GetInt32()));
        }
        finally
        {
            foreach (var response in responses)
                response.Dispose();
        }
    }

    private static async Task<(Guid Id, string Token)> CreateScenario(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync("/api/scenarios", ValidScenario());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var root = json.RootElement;
        var token = root.GetProperty("conversionToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(token));
        Assert.False(root.TryGetProperty("ownerUserId", out _));
        return (root.GetProperty("id").GetGuid(), token!);
    }

    private static ConvertMortgageScenarioRequest ConversionRequest(Guid id, string token) =>
        new() { ScenarioId = id, ConversionToken = token };

    private static MortgageScenarioRequest ValidScenario() =>
        new()
        {
            PropertyPrice = 250000m,
            DownPayment = 50000m,
            LoanPeriodYears = 25,
            MonthlyNetIncome = 3500m,
            ExistingLoanPayments = 200m,
            OtherMonthlyIncome = 0m
        };
}
