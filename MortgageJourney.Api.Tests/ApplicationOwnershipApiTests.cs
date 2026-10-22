using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class ApplicationOwnershipApiTests(DevelopmentApiFactory factory)
    : IClassFixture<DevelopmentApiFactory>
{
    [Fact]
    public async Task AllApplicationEndpoints_RequireAuthentication()
    {
        using var client = factory.CreateClient();
        var id = Guid.NewGuid();
        var requests = new (HttpMethod Method, string Path, object? Body)[]
        {
            (HttpMethod.Post, "/api/applications", null),
            (HttpMethod.Get, $"/api/applications/{id}", null),
            (HttpMethod.Get, $"/api/applications/{id}/review", null),
            (HttpMethod.Get, $"/api/applications/{id}/missing-fields", null),
            (HttpMethod.Get, $"/api/applications/{id}/validation", null),
            (HttpMethod.Post, $"/api/applications/{id}/offers", null),
            (HttpMethod.Get, $"/api/applications/{id}/offers", null),
            (HttpMethod.Get, $"/api/applications/{id}/recommendation", null),
            (HttpMethod.Get, $"/api/applications/{id}/summary", null),
            (HttpMethod.Post, $"/api/applications/{id}/simulate", new { downPayment = 40000 }),
            (HttpMethod.Post, $"/api/applications/{id}/submit", new { confirmed = true }),
            (HttpMethod.Put, $"/api/applications/{id}/selected-offer", new { offerId = Guid.NewGuid() }),
            (HttpMethod.Put, $"/api/applications/{id}/personal-info", new { firstName = "A" }),
            (HttpMethod.Put, $"/api/applications/{id}/employment", new { monthlyNetIncome = 1 }),
            (HttpMethod.Put, $"/api/applications/{id}/financial-info", new { existingLoanPayments = 0 }),
            (HttpMethod.Put, $"/api/applications/{id}/property", new { propertyPrice = 1 })
        };

        foreach (var request in requests)
        {
            using var message = new HttpRequestMessage(request.Method, request.Path);
            if (request.Body is not null)
                message.Content = JsonContent.Create(request.Body);
            using var response = await client.SendAsync(message);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        using var sample = await client.PostAsync("/api/dev/sample-application", null);
        Assert.Equal(HttpStatusCode.Unauthorized, sample.StatusCode);
    }

    [Fact]
    public async Task UserCannotAccessOrMutateAnotherUsersApplicationAcrossApplicationEndpoints()
    {
        using var userA = await TestAuthentication.CreateClientAsUserAsync(factory, "test-user-a");
        using var userB = await TestAuthentication.CreateClientAsUserAsync(factory, "test-user-b");
        using var create = await userB.PostAsync("/api/applications", null);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        using var created = await System.Text.Json.JsonDocument.ParseAsync(
            await create.Content.ReadAsStreamAsync());
        var id = created.RootElement.GetProperty("id").GetGuid();

        var requests = new (HttpMethod Method, string Path, object? Body)[]
        {
            (HttpMethod.Get, $"/api/applications/{id}", null),
            (HttpMethod.Get, $"/api/applications/{id}/review", null),
            (HttpMethod.Get, $"/api/applications/{id}/missing-fields", null),
            (HttpMethod.Get, $"/api/applications/{id}/validation", null),
            (HttpMethod.Post, $"/api/applications/{id}/offers", null),
            (HttpMethod.Get, $"/api/applications/{id}/offers", null),
            (HttpMethod.Get, $"/api/applications/{id}/recommendation", null),
            (HttpMethod.Get, $"/api/applications/{id}/summary", null),
            (HttpMethod.Post, $"/api/applications/{id}/simulate", new { downPayment = 40000 }),
            (HttpMethod.Post, $"/api/applications/{id}/submit", new { confirmed = true }),
            (HttpMethod.Put, $"/api/applications/{id}/selected-offer", new { offerId = Guid.NewGuid() }),
            (HttpMethod.Put, $"/api/applications/{id}/personal-info", new { firstName = "Attacker" }),
            (HttpMethod.Put, $"/api/applications/{id}/employment", new { monthlyNetIncome = 1 }),
            (HttpMethod.Put, $"/api/applications/{id}/financial-info", new { existingLoanPayments = 0 }),
            (HttpMethod.Put, $"/api/applications/{id}/property", new { propertyPrice = 1 })
        };

        foreach (var request in requests)
        {
            using var message = new HttpRequestMessage(request.Method, request.Path);
            if (request.Body is not null)
                message.Content = JsonContent.Create(request.Body);
            using var response = await userA.SendAsync(message);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        using var ownerGet = await userB.GetAsync($"/api/applications/{id}");
        Assert.Equal(HttpStatusCode.OK, ownerGet.StatusCode);
        using var ownerState = await System.Text.Json.JsonDocument.ParseAsync(
            await ownerGet.Content.ReadAsStreamAsync());
        Assert.Equal(id, ownerState.RootElement.GetProperty("id").GetGuid());

        using var forgedCreate = await userA.PostAsJsonAsync(
            "/api/applications",
            new { ownerUserId = "test-user-b" });
        Assert.Equal(HttpStatusCode.Created, forgedCreate.StatusCode);
        using var forgedCreated = await System.Text.Json.JsonDocument.ParseAsync(
            await forgedCreate.Content.ReadAsStreamAsync());
        var forgedOwnerId = forgedCreated.RootElement.GetProperty("id").GetGuid();
        using var userAGet = await userA.GetAsync($"/api/applications/{forgedOwnerId}");
        using var userBGet = await userB.GetAsync($"/api/applications/{forgedOwnerId}");
        Assert.Equal(HttpStatusCode.OK, userAGet.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, userBGet.StatusCode);
    }

    [Fact]
    public async Task GuestScenarioAndKnowledgeJourneyRemainsAvailable()
    {
        using var client = factory.CreateClient();
        using var scenario = await client.PostAsJsonAsync(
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
        Assert.Equal(HttpStatusCode.Created, scenario.StatusCode);

        using var created = await System.Text.Json.JsonDocument.ParseAsync(
            await scenario.Content.ReadAsStreamAsync());
        var scenarioId = created.RootElement.GetProperty("id").GetGuid();
        using var get = await client.GetAsync($"/api/scenarios/{scenarioId}");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        using var offers = await client.PostAsync($"/api/scenarios/{scenarioId}/offers", null);
        Assert.Equal(HttpStatusCode.OK, offers.StatusCode);

        using var copilot = await client.PostAsJsonAsync(
            "/api/copilot/interactions",
            new { capability = "knowledge.lookup", message = "interest rate" });
        Assert.Equal(HttpStatusCode.OK, copilot.StatusCode);
    }
}
