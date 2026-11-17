using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class ApplicationsApiContractTests(DevelopmentApiFactory factory)
    : IClassFixture<DevelopmentApiFactory>
{
    [Fact]
    public async Task CreateGetAndUpdate_UseStableApplicationResponse()
    {
        using var client = await TestAuthentication.CreateClientAsUserAsync(factory, "test-user-a");
        using var create = await client.PostAsync("/api/applications", content: null);

        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        Assert.NotNull(create.Headers.Location);
        using var created = await JsonDocument.ParseAsync(await create.Content.ReadAsStreamAsync());
        var id = created.RootElement.GetProperty("id").GetGuid();
        Assert.False(created.RootElement.TryGetProperty("ownerUserId", out _));
        Assert.Equal("Draft", created.RootElement.GetProperty("status").GetString());
        Assert.Equal("personal-info", created.RootElement.GetProperty("currentStep").GetString());

        using var get = await client.GetAsync($"/api/applications/{id}");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        using var state = await JsonDocument.ParseAsync(await get.Content.ReadAsStreamAsync());
        Assert.Equal(id, state.RootElement.GetProperty("id").GetGuid());
        Assert.True(state.RootElement.TryGetProperty("personalInfo", out _));
        Assert.True(state.RootElement.TryGetProperty("offers", out _));

        using var update = await client.PutAsJsonAsync(
            $"/api/applications/{id}/personal-info",
            PersonalInfo());
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        using var response = await JsonDocument.ParseAsync(await update.Content.ReadAsStreamAsync());
        Assert.Equal("employment", response.RootElement.GetProperty("currentStep").GetString());
        Assert.Equal("Draft", response.RootElement.GetProperty("status").GetString());
    }

    [Fact]
    public async Task InvalidSectionRequest_ReturnsStructuredBusinessValidationError()
    {
        using var client = await TestAuthentication.CreateClientAsUserAsync(factory, "test-user-a");
        var id = await CreateDraft(client);

        using var response = await client.PutAsJsonAsync(
            $"/api/applications/{id}/personal-info",
            new
            {
                firstName = "Taylor",
                lastName = "Example",
                birthDate = "1990-01-01",
                email = "invalid-email",
                phone = "555123",
                maritalStatus = "single",
                dependants = 0
            });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        using var error = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        Assert.Equal("VALIDATION_FAILED", error.RootElement.GetProperty("code").GetString());
        Assert.Contains(
            error.RootElement.GetProperty("issues").EnumerateArray(),
            issue => issue.GetProperty("code").GetString() == "INVALID_EMAIL");
    }

    [Fact]
    public async Task InvalidJsonBinding_UsesBadRequestEnvelope()
    {
        using var client = await TestAuthentication.CreateClientAsUserAsync(factory, "test-user-a");
        using var response = await client.PutAsync(
            $"/api/applications/{Guid.NewGuid()}/personal-info",
            new StringContent("{\"birthDate\":\"not-a-date\"}", System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var error = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        Assert.Equal("INVALID_REQUEST", error.RootElement.GetProperty("code").GetString());
        Assert.True(error.RootElement.GetProperty("issues").GetArrayLength() > 0);
    }

    [Fact]
    public async Task EditingEarlierSectionInvalidatesOffersAndDerivesNextStepAgain()
    {
        using var client = await TestAuthentication.CreateClientAsUserAsync(factory, "test-user-a");
        var id = await CreateCompleteApplication(client);
        using var generate = await client.PostAsync($"/api/applications/{id}/offers", content: null);
        Assert.Equal(HttpStatusCode.OK, generate.StatusCode);
        using var recommendation = await client.GetAsync($"/api/applications/{id}/recommendation");
        Assert.Equal(HttpStatusCode.OK, recommendation.StatusCode);

        using var update = await client.PutAsJsonAsync(
            $"/api/applications/{id}/personal-info",
            new
            {
                firstName = "Mark",
                lastName = "Test",
                birthDate = "2003-05-10",
                email = "mark@example.com",
                phone = "55599999",
                maritalStatus = "single",
                dependants = 0
            });

        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        using var updated = await JsonDocument.ParseAsync(await update.Content.ReadAsStreamAsync());
        Assert.Equal("ReadyForOffers", updated.RootElement.GetProperty("status").GetString());
        Assert.Equal("offers", updated.RootElement.GetProperty("currentStep").GetString());
        Assert.Empty(updated.RootElement.GetProperty("offers").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, updated.RootElement.GetProperty("recommendation").ValueKind);
    }

    [Fact]
    public async Task OfferGenerationRecommendationAndSimulation_FollowApplicationFlow()
    {
        using var client = await TestAuthentication.CreateClientAsUserAsync(factory, "test-user-a");
        var draftId = await CreateDraft(client);

        using var incompleteOffers = await client.PostAsync(
            $"/api/applications/{draftId}/offers",
            content: null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, incompleteOffers.StatusCode);
        using (var error = await JsonDocument.ParseAsync(await incompleteOffers.Content.ReadAsStreamAsync()))
            Assert.Equal("APPLICATION_INCOMPLETE", error.RootElement.GetProperty("code").GetString());

        var id = await CreateCompleteApplication(client);
        using var generate = await client.PostAsync($"/api/applications/{id}/offers", content: null);
        Assert.Equal(HttpStatusCode.OK, generate.StatusCode);
        using var offersJson = await JsonDocument.ParseAsync(await generate.Content.ReadAsStreamAsync());
        Assert.Equal(3, offersJson.RootElement.GetArrayLength());

        using var getOffers = await client.GetAsync($"/api/applications/{id}/offers");
        Assert.Equal(HttpStatusCode.OK, getOffers.StatusCode);
        using var recommendation = await client.GetAsync($"/api/applications/{id}/recommendation");
        Assert.Equal(HttpStatusCode.OK, recommendation.StatusCode);

        using var simulate = await client.PostAsJsonAsync(
            $"/api/applications/{id}/simulate",
            new { downPayment = 40000 });
        Assert.Equal(HttpStatusCode.OK, simulate.StatusCode);
        using var simulation = await JsonDocument.ParseAsync(await simulate.Content.ReadAsStreamAsync());
        Assert.Equal(-10000m, simulation.RootElement.GetProperty("loanAmountDifference").GetDecimal());

        using var get = await client.GetAsync($"/api/applications/{id}");
        using var stored = await JsonDocument.ParseAsync(await get.Content.ReadAsStreamAsync());
        Assert.Equal(
            30000m,
            stored.RootElement.GetProperty("propertyInfo").GetProperty("downPayment").GetDecimal());
    }

    [Fact]
    public async Task SubmissionIsTerminalButRecommendationAndScenarioRemainAvailable()
    {
        using var client = await TestAuthentication.CreateClientAsUserAsync(factory, "test-user-a");
        var id = await CreateCompleteApplication(client);
        using var offers = await client.PostAsync($"/api/applications/{id}/offers", content: null);
        Assert.Equal(HttpStatusCode.OK, offers.StatusCode);
        using var offersJson = await JsonDocument.ParseAsync(await offers.Content.ReadAsStreamAsync());
        var selectedOfferId = offersJson.RootElement.EnumerateArray()
            .First(item => item.GetProperty("isEligible").GetBoolean())
            .GetProperty("id").GetGuid();
        using var selection = await client.PutAsJsonAsync(
            $"/api/applications/{id}/selected-offer",
            new { offerId = selectedOfferId });
        Assert.Equal(HttpStatusCode.OK, selection.StatusCode);
        using var recommendation = await client.GetAsync($"/api/applications/{id}/recommendation");
        Assert.Equal(HttpStatusCode.OK, recommendation.StatusCode);

        using var submit = await client.PostAsJsonAsync(
            $"/api/applications/{id}/submit",
            new { confirmed = true, acknowledgeDocumentWarnings = false });
        Assert.Equal(HttpStatusCode.OK, submit.StatusCode);
        using var confirmation = await JsonDocument.ParseAsync(await submit.Content.ReadAsStreamAsync());
        Assert.Equal("Submitted", confirmation.RootElement.GetProperty("status").GetString());
        Assert.Equal(selectedOfferId, confirmation.RootElement.GetProperty("selectedOffer")
            .GetProperty("id").GetGuid());
        Assert.NotEqual(default, confirmation.RootElement.GetProperty("submittedAt").GetDateTimeOffset());

        using var update = await client.PutAsJsonAsync(
            $"/api/applications/{id}/property",
            new
            {
                propertyType = "House",
                location = "Tallinn",
                propertyPrice = 170000,
                downPayment = 40000
            });
        Assert.Equal(HttpStatusCode.Conflict, update.StatusCode);
        using (var error = await JsonDocument.ParseAsync(await update.Content.ReadAsStreamAsync()))
            Assert.Equal("INVALID_SUBMISSION_STATE", error.RootElement.GetProperty("code").GetString());

        using var regenerate = await client.PostAsync($"/api/applications/{id}/offers", content: null);
        Assert.Equal(HttpStatusCode.Conflict, regenerate.StatusCode);
        using var getRecommendation = await client.GetAsync($"/api/applications/{id}/recommendation");
        Assert.Equal(HttpStatusCode.OK, getRecommendation.StatusCode);
        using var selectAfterSubmit = await client.PutAsJsonAsync(
            $"/api/applications/{id}/selected-offer",
            new { offerId = selectedOfferId });
        Assert.Equal(HttpStatusCode.Conflict, selectAfterSubmit.StatusCode);
        using var simulate = await client.PostAsJsonAsync(
            $"/api/applications/{id}/simulate",
            new { downPayment = 40000 });
        Assert.Equal(HttpStatusCode.OK, simulate.StatusCode);

        using var get = await client.GetAsync($"/api/applications/{id}");
        using var state = await JsonDocument.ParseAsync(await get.Content.ReadAsStreamAsync());
        Assert.Equal("Submitted", state.RootElement.GetProperty("status").GetString());
        Assert.Equal(
            30000m,
            state.RootElement.GetProperty("propertyInfo").GetProperty("downPayment").GetDecimal());
    }

    [Fact]
    public async Task CorrectedDocumentIncome_RecalculatesAffordabilityAndInvalidatesOldOffers()
    {
        using var client = await TestAuthentication.CreateClientAsUserAsync(factory, "test-user-a");
        var id = await CreateCompleteApplication(client);
        using var initialResponse = await client.PostAsync($"/api/applications/{id}/offers", null);
        Assert.Equal(HttpStatusCode.OK, initialResponse.StatusCode);
        using var initialOffers = await JsonDocument.ParseAsync(await initialResponse.Content.ReadAsStreamAsync());
        var original = initialOffers.RootElement.EnumerateArray()
            .First(offer => offer.GetProperty("bankName").GetString() == "Bank A (Simulated)");
        Assert.True(original.GetProperty("isEligible").GetBoolean());
        var originalId = original.GetProperty("id").GetGuid();
        var originalPayment = original.GetProperty("monthlyPayment").GetDecimal();
        var originalDsti = original.GetProperty("affordability").GetProperty("dstiPercentage").GetDecimal();

        // This is what happens when the user accepts an AI document income correction.
        await ExpectSuccess(client.PutAsJsonAsync($"/api/applications/{id}/employment",
            new { employmentType = "Employed", monthlyNetIncome = 900, otherMonthlyIncome = 0 }));
        using var replacementResponse = await client.PostAsync($"/api/applications/{id}/offers", null);
        Assert.Equal(HttpStatusCode.OK, replacementResponse.StatusCode);
        using var replacementOffers = await JsonDocument.ParseAsync(await replacementResponse.Content.ReadAsStreamAsync());
        var updated = replacementOffers.RootElement.EnumerateArray()
            .First(offer => offer.GetProperty("bankName").GetString() == "Bank A (Simulated)");

        Assert.NotEqual(originalId, updated.GetProperty("id").GetGuid());
        Assert.False(updated.GetProperty("isEligible").GetBoolean());
        Assert.False(updated.GetProperty("affordability").GetProperty("isWithinThresholds").GetBoolean());
        Assert.True(updated.GetProperty("affordability").GetProperty("dstiPercentage").GetDecimal() > originalDsti);
        // Income does not automatically change the fixed mock bank's pricing.
        Assert.Equal(originalPayment, updated.GetProperty("monthlyPayment").GetDecimal());

        using var reviewResponse = await client.GetAsync($"/api/applications/{id}/review");
        Assert.Equal(HttpStatusCode.OK, reviewResponse.StatusCode);
        using var review = await JsonDocument.ParseAsync(await reviewResponse.Content.ReadAsStreamAsync());
        Assert.False(review.RootElement.GetProperty("canSubmit").GetBoolean());
    }

    [Fact]
    public async Task DevelopmentOnlyEndpointsAndCorsAreEnvironmentScoped()
    {
        using var developmentClient = await TestAuthentication.CreateClientAsUserAsync(
            factory,
            "test-user-a");
        using var sample = await developmentClient.PostAsync(
            "/api/dev/sample-application",
            content: null);
        Assert.Equal(HttpStatusCode.Created, sample.StatusCode);

        using var openApi = await developmentClient.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, openApi.StatusCode);
        var openApiJson = await openApi.Content.ReadAsStringAsync();
        Assert.Contains("/api/applications/{id}/submit", openApiJson);
        Assert.Contains("/api/applications/{id}/review", openApiJson);
        Assert.Contains("/api/applications/{id}/selected-offer", openApiJson);
        Assert.Contains("\"Bearer\"", openApiJson);
        using var openApiDocument = JsonDocument.Parse(openApiJson);
        Assert.True(
            openApiDocument.RootElement
                .GetProperty("paths")
                .GetProperty("/api/applications")
                .GetProperty("post")
                .GetProperty("security")
                .GetArrayLength() > 0);
        using var scalar = await developmentClient.GetAsync("/scalar/v1");
        Assert.Equal(HttpStatusCode.OK, scalar.StatusCode);

        using var corsRequest = new HttpRequestMessage(HttpMethod.Options, "/api/applications")
        {
            Headers =
            {
                { "Origin", "http://localhost:3000" },
                { "Access-Control-Request-Method", "POST" }
            }
        };
        using var corsResponse = await developmentClient.SendAsync(corsRequest);
        Assert.Equal("http://localhost:3000", corsResponse.Headers.GetValues("Access-Control-Allow-Origin").Single());

        using var productionFactory = factory.WithWebHostBuilder(builder =>
            builder.UseEnvironment("Production"));
        using var productionClient = productionFactory.CreateClient();
        using var productionSample = await productionClient.PostAsync(
            "/api/dev/sample-application",
            content: null);
        using var productionOpenApi = await productionClient.GetAsync("/openapi/v1.json");
        using var productionScalar = await productionClient.GetAsync("/scalar/v1");
        Assert.Equal(HttpStatusCode.NotFound, productionSample.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, productionOpenApi.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, productionScalar.StatusCode);

        using var productionCorsRequest = new HttpRequestMessage(HttpMethod.Options, "/api/applications")
        {
            Headers =
            {
                { "Origin", "http://localhost:3000" },
                { "Access-Control-Request-Method", "POST" }
            }
        };
        using var productionCorsResponse = await productionClient.SendAsync(productionCorsRequest);
        Assert.False(productionCorsResponse.Headers.Contains("Access-Control-Allow-Origin"));
    }

    private static async Task<Guid> CreateDraft(HttpClient client)
    {
        using var response = await client.PostAsync("/api/applications", content: null);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<Guid> CreateCompleteApplication(HttpClient client)
    {
        var id = await CreateDraft(client);
        await ExpectSuccess(client.PutAsJsonAsync(
            $"/api/applications/{id}/personal-info",
            PersonalInfo()));
        await ExpectSuccess(client.PutAsJsonAsync(
            $"/api/applications/{id}/employment",
            new { employmentType = "Employed", monthlyNetIncome = 2500, otherMonthlyIncome = 0 }));
        await ExpectSuccess(client.PutAsJsonAsync(
            $"/api/applications/{id}/financial-info",
            new { existingLoanPayments = 180, creditCardLimits = 0 }));
        await ExpectSuccess(client.PutAsJsonAsync(
            $"/api/applications/{id}/property",
            new
            {
                propertyType = "Apartment",
                location = "Tallinn",
                propertyPrice = 170000,
                downPayment = 30000
            }));
        return id;
    }

    private static object PersonalInfo() => new
    {
        firstName = "Mark",
        lastName = "Test",
        birthDate = "2003-05-10",
        email = "mark@example.com",
        phone = "55512345",
        maritalStatus = "single",
        dependants = 0
    };

    private static async Task ExpectSuccess(Task<HttpResponseMessage> responseTask)
    {
        using var response = await responseTask;
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
