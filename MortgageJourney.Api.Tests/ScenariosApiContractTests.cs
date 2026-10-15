using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MortgageJourney.Api.Dtos;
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
