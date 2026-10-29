using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class CopilotApiContractTests(DevelopmentApiFactory factory)
    : IClassFixture<DevelopmentApiFactory>
{
    [Fact]
    public async Task Interact_GuestCanUseAllowListedKnowledgeWithStructuredResponse()
    {
        using var client = factory.CreateClient();
        using var create = await client.PostAsJsonAsync(
            "/api/scenarios",
            new
            {
                propertyPrice = 250000m,
                downPayment = 50000m,
                loanPeriodYears = 25,
                monthlyNetIncome = 3500m,
                existingLoanPayments = 200m,
                otherMonthlyIncome = 0m
            });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        using var createdScenario = await JsonDocument.ParseAsync(
            await create.Content.ReadAsStreamAsync());
        var scenarioId = createdScenario.RootElement.GetProperty("id").GetGuid();

        using var response = await client.PostAsJsonAsync(
            "/api/copilot/interactions",
            new
            {
                capability = "knowledge.lookup",
                message = "interest rate",
                scenarioId
            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var root = json.RootElement;
        Assert.NotEqual(Guid.Empty, root.GetProperty("requestId").GetGuid());
        Assert.Equal("knowledge.lookup", root.GetProperty("capability").GetString());
        Assert.Equal("Guest", root.GetProperty("audience").GetString());
        Assert.Contains("Interest rate:", root.GetProperty("message").GetString());
        var action = root.GetProperty("actions").EnumerateArray().Single();
        Assert.Equal("view_scenario", action.GetProperty("type").GetString());
        Assert.Equal(scenarioId, action.GetProperty("scenarioId").GetGuid());
        Assert.Empty(root.GetProperty("missingFields").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("progress").ValueKind);

        using var getScenario = await client.GetAsync($"/api/scenarios/{scenarioId}");
        using var scenario = await JsonDocument.ParseAsync(
            await getScenario.Content.ReadAsStreamAsync());
        Assert.Equal(250000m, scenario.RootElement.GetProperty("propertyPrice").GetDecimal());
        Assert.Equal(50000m, scenario.RootElement.GetProperty("downPayment").GetDecimal());
        Assert.Empty(scenario.RootElement.GetProperty("offers").EnumerateArray());
    }

    [Fact]
    public async Task Interact_AuthenticatedKnowledgeDoesNotRequireApplicationContext()
    {
        using var client = await TestAuthentication.CreateClientAsUserAsync(
            factory,
            "test-user-a");

        using var response = await client.PostAsJsonAsync(
            "/api/copilot/interactions",
            new
            {
                capability = "knowledge.lookup",
                message = "interest rate"
            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        Assert.Equal(
            "AuthenticatedApplication",
            json.RootElement.GetProperty("audience").GetString());
        Assert.Equal("knowledge.lookup", json.RootElement.GetProperty("capability").GetString());
    }

    [Fact]
    public async Task Interact_AuthenticatedApplicationProgressRemainsUnavailableWithoutContext()
    {
        using var client = await TestAuthentication.CreateClientAsUserAsync(
            factory,
            "test-user-a");

        using var response = await client.PostAsJsonAsync(
            "/api/copilot/interactions",
            new
            {
                capability = "application.progress",
                message = "Show my application progress."
            });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        Assert.Equal(
            "APPLICATION_CONTEXT_REQUIRED",
            json.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Interact_GuestCannotAccessApplicationProgress()
    {
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            "/api/copilot/interactions",
            new
            {
                capability = "application.progress",
                message = "Show my application"
            });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        Assert.Equal(
            "COPILOT_CAPABILITY_FORBIDDEN",
            json.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Interact_UnknownCapabilityReturnsStructuredUnprocessableError()
    {
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            "/api/copilot/interactions",
            new
            {
                capability = "document.extract",
                message = "Read this document"
            });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        Assert.Equal(
            "COPILOT_CAPABILITY_UNSUPPORTED",
            json.RootElement.GetProperty("code").GetString());
    }
}
