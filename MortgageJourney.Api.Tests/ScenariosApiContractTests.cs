using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;
using MortgageJourney.Api.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class ScenariosApiContractTests(DevelopmentApiFactory factory)
    : IClassFixture<DevelopmentApiFactory>
{
    [Fact]
    public async Task CreateScenario_ReturnsCreatedAnonymousScenario()
    {
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/scenarios", ValidScenario());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var root = json.RootElement;
        var id = root.GetProperty("id").GetGuid();
        Assert.NotEqual(Guid.Empty, id);
        Assert.Equal(250000m, root.GetProperty("propertyPrice").GetDecimal());
        Assert.Equal(50000m, root.GetProperty("downPayment").GetDecimal());
        Assert.Empty(root.GetProperty("offers").EnumerateArray());
        Assert.False(root.TryGetProperty("personalInfo", out _));
        Assert.False(root.TryGetProperty("email", out _));
    }

    [Fact]
    public async Task GetScenario_RetrievesCreatedScenario()
    {
        using var client = factory.CreateClient();
        var id = await CreateScenario(client);

        using var response = await client.GetAsync($"/api/scenarios/{id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        Assert.Equal(id, json.RootElement.GetProperty("id").GetGuid());
        Assert.Equal(3500m, json.RootElement.GetProperty("monthlyNetIncome").GetDecimal());
    }

    [Fact]
    public async Task UpdateScenario_ReturnsUpdatedFinancialData()
    {
        using var client = factory.CreateClient();
        var id = await CreateScenario(client);
        var updatedRequest = ValidScenario() with
        {
            PropertyPrice = 300000m,
            DownPayment = 60000m,
            LoanPeriodYears = 20
        };

        using var update = await client.PutAsJsonAsync(
            $"/api/scenarios/{id}",
            updatedRequest);

        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        using var updated = await JsonDocument.ParseAsync(await update.Content.ReadAsStreamAsync());
        Assert.Equal(300000m, updated.RootElement.GetProperty("propertyPrice").GetDecimal());
        Assert.Equal(60000m, updated.RootElement.GetProperty("downPayment").GetDecimal());
        Assert.Equal(20, updated.RootElement.GetProperty("loanPeriodYears").GetInt32());
        Assert.Empty(updated.RootElement.GetProperty("offers").EnumerateArray());

        using var get = await client.GetAsync($"/api/scenarios/{id}");
        using var stored = await JsonDocument.ParseAsync(await get.Content.ReadAsStreamAsync());
        Assert.Equal(300000m, stored.RootElement.GetProperty("propertyPrice").GetDecimal());
    }

    [Fact]
    public async Task GenerateOffers_ReturnsIndicativeSimulationAndPersistsOffersForGet()
    {
        using var client = factory.CreateClient();
        var id = await CreateScenario(client);

        using var generate = await client.PostAsync($"/api/scenarios/{id}/offers", content: null);

        Assert.Equal(HttpStatusCode.OK, generate.StatusCode);
        using var generated = await JsonDocument.ParseAsync(await generate.Content.ReadAsStreamAsync());
        var generatedRoot = generated.RootElement;
        Assert.Equal(id, generatedRoot.GetProperty("scenarioId").GetGuid());
        Assert.True(generatedRoot.GetProperty("isIndicativeSimulation").GetBoolean());
        Assert.Contains(
            "indicative simulations",
            generatedRoot.GetProperty("disclosure").GetString(),
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "not real bank offers or loan approvals",
            generatedRoot.GetProperty("disclosure").GetString(),
            StringComparison.OrdinalIgnoreCase);
        Assert.Equal(3, generatedRoot.GetProperty("offers").GetArrayLength());
        foreach (var offer in generatedRoot.GetProperty("offers").EnumerateArray())
        {
            Assert.Contains(
                "Simulated",
                offer.GetProperty("bankName").GetString(),
                StringComparison.Ordinal);
            Assert.True(offer.GetProperty("monthlyPayment").GetDecimal() > 0m);

            var affordability = offer.GetProperty("affordability");
            Assert.True(affordability.GetProperty("isAssessmentComplete").GetBoolean());
            Assert.Equal(
                offer.GetProperty("loanAmount").GetDecimal(),
                affordability.GetProperty("loanAmount").GetDecimal());
            Assert.Equal(
                Math.Max(6m, offer.GetProperty("totalInterestRate").GetDecimal()),
                affordability.GetProperty("stressTestAnnualInterestRatePercentage").GetDecimal());
            Assert.True(affordability.GetProperty("isLtvWithinLimit").ValueKind is
                JsonValueKind.True or JsonValueKind.False);
            Assert.True(affordability.GetProperty("isDstiWithinLimit").ValueKind is
                JsonValueKind.True or JsonValueKind.False);
            Assert.True(affordability.GetProperty("isLoanTermWithinLimit").ValueKind is
                JsonValueKind.True or JsonValueKind.False);
            Assert.Contains(
                "not a bank decision",
                affordability.GetProperty("assessmentDisclaimer").GetString(),
                StringComparison.OrdinalIgnoreCase);
        }

        using var get = await client.GetAsync($"/api/scenarios/{id}");
        using var stored = await JsonDocument.ParseAsync(await get.Content.ReadAsStreamAsync());
        var storedOffers = stored.RootElement.GetProperty("offers");
        Assert.Equal(3, storedOffers.GetArrayLength());
        Assert.Equal(
            generatedRoot.GetProperty("offers").EnumerateArray()
                .Select(offer => offer.GetProperty("id").GetGuid()).Order(),
            storedOffers.EnumerateArray()
                .Select(offer => offer.GetProperty("id").GetGuid()).Order());
        Assert.All(storedOffers.EnumerateArray(), offer =>
            Assert.True(offer.TryGetProperty("affordability", out _)));
        Assert.Equal(
            generatedRoot.GetProperty("disclosure").GetString(),
            stored.RootElement.GetProperty("offerDisclosure").GetString());
    }

    [Fact]
    public async Task GetScenario_IncompleteAssessmentPreservesInconclusiveThresholdStatus()
    {
        using var client = factory.CreateClient();
        var id = await CreateScenario(client);
        using var generate = await client.PostAsync($"/api/scenarios/{id}/offers", content: null);
        Assert.Equal(HttpStatusCode.OK, generate.StatusCode);

        var store = factory.Services.GetRequiredService<MortgageScenarioStore>();
        store.Execute(id, scenario =>
        {
            scenario.MonthlyNetIncome = null;
            return scenario;
        });

        using var get = await client.GetAsync($"/api/scenarios/{id}");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        using var json = await JsonDocument.ParseAsync(await get.Content.ReadAsStreamAsync());
        var offer = json.RootElement.GetProperty("offers").EnumerateArray().First();
        var assessment = offer.GetProperty("affordability");

        Assert.False(assessment.GetProperty("isAssessmentComplete").GetBoolean());
        Assert.Equal(
            JsonValueKind.Null,
            assessment.GetProperty("isWithinThresholds").ValueKind);
        Assert.Equal(
            JsonValueKind.Null,
            assessment.GetProperty("isDstiWithinLimit").ValueKind);
        Assert.True(assessment.GetProperty("isLtvWithinLimit").GetBoolean());
        Assert.True(assessment.GetProperty("isLoanTermWithinLimit").GetBoolean());
    }

    [Fact]
    public async Task GenerateOffers_UnknownScenarioReturnsStructuredNotFound()
    {
        using var client = factory.CreateClient();

        using var response = await client.PostAsync(
            $"/api/scenarios/{Guid.NewGuid()}/offers",
            content: null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        Assert.Equal("SCENARIO_NOT_FOUND", json.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task GenerateOffers_InvalidStoredScenarioReturnsStructuredValidationError()
    {
        using var client = factory.CreateClient();
        var store = factory.Services.GetRequiredService<MortgageScenarioStore>();
        var invalidScenario = store.Create(new MortgageScenario
        {
            PropertyPrice = 0m,
            DownPayment = 0m,
            LoanPeriodYears = 25,
            MonthlyNetIncome = 3500m,
            ExistingLoanPayments = 0m
        });

        using var response = await client.PostAsync(
            $"/api/scenarios/{invalidScenario.Id}/offers",
            content: null);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        Assert.Equal("VALIDATION_FAILED", json.RootElement.GetProperty("code").GetString());
        Assert.Contains(
            json.RootElement.GetProperty("issues").EnumerateArray(),
            issue => issue.GetProperty("code").GetString() == "INVALID_PROPERTY_PRICE");
    }

    [Fact]
    public async Task UpdatingScenarioAfterOfferGenerationInvalidatesOffersAndDisclosure()
    {
        using var client = factory.CreateClient();
        var id = await CreateScenario(client);

        using var generate = await client.PostAsync($"/api/scenarios/{id}/offers", content: null);
        Assert.Equal(HttpStatusCode.OK, generate.StatusCode);
        using var update = await client.PutAsJsonAsync(
            $"/api/scenarios/{id}",
            ValidScenario() with { PropertyPrice = 300000m, DownPayment = 60000m });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        using var get = await client.GetAsync($"/api/scenarios/{id}");
        using var scenario = await JsonDocument.ParseAsync(await get.Content.ReadAsStreamAsync());
        Assert.Empty(scenario.RootElement.GetProperty("offers").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, scenario.RootElement.GetProperty("offerDisclosure").ValueKind);
    }

    [Fact]
    public async Task GetScenario_UnknownIdReturnsStructuredNotFound()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync($"/api/scenarios/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        Assert.Equal("SCENARIO_NOT_FOUND", json.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task InvalidScenarioRequest_ReturnsStructuredValidationError()
    {
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            "/api/scenarios",
            ValidScenario() with { PropertyPrice = 0m });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        Assert.Equal("VALIDATION_FAILED", json.RootElement.GetProperty("code").GetString());
        Assert.Contains(
            json.RootElement.GetProperty("issues").EnumerateArray(),
            issue => issue.GetProperty("code").GetString() == "INVALID_PROPERTY_PRICE");
    }

    [Fact]
    public async Task InvalidJsonBinding_UsesStructuredBadRequestEnvelope()
    {
        using var client = factory.CreateClient();

        using var response = await client.PostAsync(
            "/api/scenarios",
            new StringContent(
                "{\"loanPeriodYears\":\"invalid\"}",
                System.Text.Encoding.UTF8,
                "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        Assert.Equal("INVALID_REQUEST", json.RootElement.GetProperty("code").GetString());
        Assert.True(json.RootElement.GetProperty("issues").GetArrayLength() > 0);
    }

    [Fact]
    public async Task UpdateScenario_UnknownIdReturnsNotFoundBeforeValidationError()
    {
        using var client = factory.CreateClient();

        using var response = await client.PutAsJsonAsync(
            $"/api/scenarios/{Guid.NewGuid()}",
            ValidScenario() with { PropertyPrice = 0m });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static async Task<Guid> CreateScenario(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync("/api/scenarios", ValidScenario());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        return json.RootElement.GetProperty("id").GetGuid();
    }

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
