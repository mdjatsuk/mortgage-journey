using System.Net;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class ApplicationReviewSubmissionApiTests(DocumentApiFactory factory)
    : IClassFixture<DocumentApiFactory>
{
    [Fact]
    public async Task OfferSelectionRequiresAnEligibleOfferFromTheCurrentOfferSetAndIsCleared()
    {
        using var client = await AuthenticatedClient("test-user-a");
        var applicationId = await CreateCompleteApplication(client);
        var otherApplicationId = await CreateCompleteApplication(client);
        using var offers = await GenerateOffers(client, applicationId);
        using var foreignOffers = await GenerateOffers(client, otherApplicationId);

        var ineligibleId = offers.RootElement.EnumerateArray()
            .First(offer => !offer.GetProperty("isEligible").GetBoolean())
            .GetProperty("id").GetGuid();
        var foreignId = foreignOffers.RootElement.EnumerateArray().First()
            .GetProperty("id").GetGuid();
        using var recommendationResponse = await client.GetAsync(
            $"/api/applications/{applicationId}/recommendation");
        Assert.Equal(HttpStatusCode.OK, recommendationResponse.StatusCode);
        using var recommendation = await JsonDocument.ParseAsync(
            await recommendationResponse.Content.ReadAsStreamAsync());
        var recommendedOfferId = recommendation.RootElement.GetProperty("offerId").GetGuid();
        var eligibleId = offers.RootElement.EnumerateArray()
            .First(offer =>
                offer.GetProperty("isEligible").GetBoolean() &&
                offer.GetProperty("id").GetGuid() != recommendedOfferId)
            .GetProperty("id").GetGuid();

        using var unknown = await SelectOffer(client, applicationId, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unknown.StatusCode);
        using var ineligible = await SelectOffer(client, applicationId, ineligibleId);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, ineligible.StatusCode);
        using var foreign = await SelectOffer(client, applicationId, foreignId);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, foreign.StatusCode);

        using var selected = await SelectOffer(client, applicationId, eligibleId);
        Assert.Equal(HttpStatusCode.OK, selected.StatusCode);
        using var selectedJson = await JsonDocument.ParseAsync(await selected.Content.ReadAsStreamAsync());
        Assert.Equal(eligibleId, selectedJson.RootElement.GetProperty("selectedOfferId").GetGuid());
        Assert.Equal(eligibleId, selectedJson.RootElement.GetProperty("selectedOffer")
            .GetProperty("id").GetGuid());

        using var regenerated = await client.PostAsync(
            $"/api/applications/{applicationId}/offers",
            content: null);
        Assert.Equal(HttpStatusCode.OK, regenerated.StatusCode);
        using var stateAfterRegeneration = await GetApplication(client, applicationId);
        Assert.Equal(JsonValueKind.Null, stateAfterRegeneration.RootElement
            .GetProperty("selectedOfferId").ValueKind);
        using var stale = await SelectOffer(client, applicationId, eligibleId);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, stale.StatusCode);

        using var currentOffers = await GetOffers(client, applicationId);
        var currentEligibleId = currentOffers.RootElement.EnumerateArray()
            .First(offer => offer.GetProperty("isEligible").GetBoolean())
            .GetProperty("id").GetGuid();
        using var selectedAgain = await SelectOffer(client, applicationId, currentEligibleId);
        Assert.Equal(HttpStatusCode.OK, selectedAgain.StatusCode);

        using var regeneratedAgain = await client.PostAsync(
            $"/api/applications/{applicationId}/offers",
            content: null);
        Assert.Equal(HttpStatusCode.OK, regeneratedAgain.StatusCode);
        using var stateAfterSecondRegeneration = await GetApplication(client, applicationId);
        Assert.Equal(JsonValueKind.Null, stateAfterSecondRegeneration.RootElement
            .GetProperty("selectedOfferId").ValueKind);
        using var secondCurrentOffers = await GetOffers(client, applicationId);
        var secondCurrentEligibleId = secondCurrentOffers.RootElement.EnumerateArray()
            .First(offer => offer.GetProperty("isEligible").GetBoolean())
            .GetProperty("id").GetGuid();
        using var finalSelection = await SelectOffer(client, applicationId, secondCurrentEligibleId);
        Assert.Equal(HttpStatusCode.OK, finalSelection.StatusCode);

        using var changed = await client.PutAsJsonAsync(
            $"/api/applications/{applicationId}/personal-info",
            PersonalInfo("Taylor"));
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        using var changedJson = await JsonDocument.ParseAsync(await changed.Content.ReadAsStreamAsync());
        Assert.Empty(changedJson.RootElement.GetProperty("offers").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, changedJson.RootElement.GetProperty("selectedOfferId").ValueKind);
        Assert.Equal(JsonValueKind.Null, changedJson.RootElement.GetProperty("selectedOffer").ValueKind);
    }

    [Fact]
    public async Task ReviewShowsCurrentDataDocumentWarningsAndAdvisoryRecommendation()
    {
        using var client = await AuthenticatedClient("test-user-a");
        var applicationId = await CreateCompleteApplication(client);
        var documentId = await UploadTxt(
            client,
            applicationId,
            "Synthetic Jane Doe payslip for May 2026. 3500 EUR monthly.");
        using var analysis = await client.PostAsync(
            $"/api/applications/{applicationId}/documents/{documentId}/analyze",
            content: null);
        Assert.Equal(HttpStatusCode.OK, analysis.StatusCode);

        using var offers = await GenerateOffers(client, applicationId);
        var selectedOfferId = offers.RootElement.EnumerateArray()
            .First(offer => offer.GetProperty("isEligible").GetBoolean())
            .GetProperty("id").GetGuid();
        using var selected = await SelectOffer(client, applicationId, selectedOfferId);
        Assert.Equal(HttpStatusCode.OK, selected.StatusCode);
        using var recommendation = await client.GetAsync(
            $"/api/applications/{applicationId}/recommendation");
        Assert.Equal(HttpStatusCode.OK, recommendation.StatusCode);

        using var reviewResponse = await client.GetAsync($"/api/applications/{applicationId}/review");
        Assert.Equal(HttpStatusCode.OK, reviewResponse.StatusCode);
        using var review = await JsonDocument.ParseAsync(await reviewResponse.Content.ReadAsStreamAsync());
        var root = review.RootElement;
        Assert.Equal(applicationId, root.GetProperty("applicationId").GetGuid());
        Assert.Equal("OffersGenerated", root.GetProperty("status").GetString());
        Assert.Equal(170000m, root.GetProperty("loanAmount").GetDecimal());
        Assert.Equal(selectedOfferId, root.GetProperty("selectedOfferId").GetGuid());
        Assert.Equal(selectedOfferId, root.GetProperty("selectedOffer").GetProperty("id").GetGuid());
        Assert.NotEqual(JsonValueKind.Null, root.GetProperty("recommendation").ValueKind);
        Assert.True(root.GetProperty("canSubmit").GetBoolean());
        Assert.Empty(root.GetProperty("blockingIssues").EnumerateArray());
        var document = Assert.Single(root.GetProperty("documents").EnumerateArray());
        Assert.Equal(documentId, document.GetProperty("documentId").GetGuid());
        Assert.Equal("analyzed", document.GetProperty("processingStatus").GetString());
        Assert.False(document.GetProperty("analysisIsStale").GetBoolean());
        Assert.Contains(
            root.GetProperty("warnings").EnumerateArray(),
            warning => warning.GetString()!.Contains("1000 EUR higher", StringComparison.OrdinalIgnoreCase));
        Assert.False(document.TryGetProperty("extractedFields", out _));
    }

    [Fact]
    public async Task ReviewMarksCachedAnalysisStaleAfterComparedApplicationInputChanges()
    {
        using var client = await AuthenticatedClient("test-user-a");
        var applicationId = await CreateCompleteApplication(client);
        var documentId = await UploadTxt(client, applicationId, "Synthetic Jane Doe payslip 2500 EUR monthly.");
        using var analysis = await client.PostAsync(
            $"/api/applications/{applicationId}/documents/{documentId}/analyze",
            content: null);
        Assert.Equal(HttpStatusCode.OK, analysis.StatusCode);

        using var update = await client.PutAsJsonAsync(
            $"/api/applications/{applicationId}/employment",
            new { employmentType = "Employed", monthlyNetIncome = 3000, otherMonthlyIncome = 0 });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        using var response = await client.GetAsync($"/api/applications/{applicationId}/review");
        using var review = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var document = Assert.Single(review.RootElement.GetProperty("documents").EnumerateArray());
        Assert.True(document.GetProperty("analysisIsStale").GetBoolean());
        Assert.Contains(
            document.GetProperty("warnings").EnumerateArray(),
            warning => warning.GetString()!.Contains("out of date", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(
            review.RootElement.GetProperty("blockingIssues").EnumerateArray(),
            issue => issue.GetProperty("code").GetString() == "OFFERS_REQUIRED");
    }

    [Fact]
    public async Task SubmissionRevalidatesReadinessRequiresConfirmationAndPreservesSelectedOffer()
    {
        using var client = await AuthenticatedClient("test-user-a");
        var draftId = await CreateApplication(client);
        using var incomplete = await Submit(client, draftId, confirmed: true);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, incomplete.StatusCode);
        using var incompleteReviewResponse = await client.GetAsync($"/api/applications/{draftId}/review");
        using var incompleteReview = await JsonDocument.ParseAsync(
            await incompleteReviewResponse.Content.ReadAsStreamAsync());
        Assert.False(incompleteReview.RootElement.GetProperty("canSubmit").GetBoolean());
        Assert.NotEmpty(incompleteReview.RootElement.GetProperty("missingRequiredFields").EnumerateArray());

        var applicationId = await CreateCompleteApplication(client);
        using var withoutOffers = await Submit(client, applicationId, confirmed: true);
        Assert.Equal(HttpStatusCode.Conflict, withoutOffers.StatusCode);
        using (var error = await JsonDocument.ParseAsync(await withoutOffers.Content.ReadAsStreamAsync()))
            Assert.Equal("OFFERS_UNAVAILABLE", error.RootElement.GetProperty("code").GetString());

        using var offers = await GenerateOffers(client, applicationId);
        var eligibleOfferId = offers.RootElement.EnumerateArray()
            .First(offer => offer.GetProperty("isEligible").GetBoolean())
            .GetProperty("id").GetGuid();
        using var notSelected = await Submit(client, applicationId, confirmed: true);
        Assert.Equal(HttpStatusCode.Conflict, notSelected.StatusCode);
        using (var error = await JsonDocument.ParseAsync(await notSelected.Content.ReadAsStreamAsync()))
            Assert.Equal("OFFER_SELECTION_REQUIRED", error.RootElement.GetProperty("code").GetString());
        using var unselectedReviewResponse = await client.GetAsync(
            $"/api/applications/{applicationId}/review");
        using var unselectedReview = await JsonDocument.ParseAsync(
            await unselectedReviewResponse.Content.ReadAsStreamAsync());
        Assert.False(unselectedReview.RootElement.GetProperty("canSubmit").GetBoolean());
        Assert.Contains(
            unselectedReview.RootElement.GetProperty("blockingIssues").EnumerateArray(),
            issue => issue.GetProperty("code").GetString() == "OFFER_SELECTION_REQUIRED");

        using var selected = await SelectOffer(client, applicationId, eligibleOfferId);
        Assert.Equal(HttpStatusCode.OK, selected.StatusCode);
        using var noConfirmation = await Submit(client, applicationId, confirmed: false);
        Assert.Equal(HttpStatusCode.BadRequest, noConfirmation.StatusCode);
        using (var error = await JsonDocument.ParseAsync(await noConfirmation.Content.ReadAsStreamAsync()))
            Assert.Equal("SUBMISSION_CONFIRMATION_REQUIRED", error.RootElement.GetProperty("code").GetString());

        using var success = await Submit(client, applicationId, confirmed: true);
        Assert.Equal(HttpStatusCode.OK, success.StatusCode);
        using var confirmation = await JsonDocument.ParseAsync(await success.Content.ReadAsStreamAsync());
        Assert.Equal("Submitted", confirmation.RootElement.GetProperty("status").GetString());
        Assert.Equal(eligibleOfferId, confirmation.RootElement.GetProperty("selectedOffer")
            .GetProperty("id").GetGuid());
        Assert.Contains("simulated", confirmation.RootElement.GetProperty("message").GetString(),
            StringComparison.OrdinalIgnoreCase);
        var submittedAt = confirmation.RootElement.GetProperty("submittedAt").GetDateTimeOffset();

        using var storedResponse = await GetApplication(client, applicationId);
        Assert.Equal("Submitted", storedResponse.RootElement.GetProperty("status").GetString());
        Assert.Equal(eligibleOfferId, storedResponse.RootElement.GetProperty("selectedOfferId").GetGuid());
        Assert.Equal(submittedAt, storedResponse.RootElement.GetProperty("submittedAt").GetDateTimeOffset());
        Assert.Equal(JsonValueKind.Null, storedResponse.RootElement.GetProperty("recommendation").ValueKind);
        using var postSubmitRecommendation = await client.GetAsync(
            $"/api/applications/{applicationId}/recommendation");
        Assert.Equal(HttpStatusCode.Conflict, postSubmitRecommendation.StatusCode);
        using var repeated = await Submit(client, applicationId, confirmed: true);
        Assert.Equal(HttpStatusCode.Conflict, repeated.StatusCode);

        using var selectionAfterSubmission = await SelectOffer(client, applicationId, eligibleOfferId);
        Assert.Equal(HttpStatusCode.Conflict, selectionAfterSubmission.StatusCode);
        using var updateAfterSubmission = await client.PutAsJsonAsync(
            $"/api/applications/{applicationId}/personal-info",
            PersonalInfo("After"));
        Assert.Equal(HttpStatusCode.Conflict, updateAfterSubmission.StatusCode);
    }

    [Fact]
    public async Task DocumentWarningsRequireAcknowledgmentAndDocumentChangesStopAfterSubmission()
    {
        using var client = await AuthenticatedClient("test-user-a");
        var applicationId = await CreateCompleteApplication(client);
        var documentId = await UploadTxt(client, applicationId, "Synthetic Jane Doe payslip for May 2026. 3500 EUR monthly.");
        using var analysis = await client.PostAsync(
            $"/api/applications/{applicationId}/documents/{documentId}/analyze",
            content: null);
        Assert.Equal(HttpStatusCode.OK, analysis.StatusCode);

        using var offers = await GenerateOffers(client, applicationId);
        var offerId = offers.RootElement.EnumerateArray()
            .First(offer => offer.GetProperty("isEligible").GetBoolean())
            .GetProperty("id").GetGuid();
        using var selection = await SelectOffer(client, applicationId, offerId);
        Assert.Equal(HttpStatusCode.OK, selection.StatusCode);

        using var noAck = await Submit(client, applicationId, confirmed: true);
        Assert.Equal(HttpStatusCode.BadRequest, noAck.StatusCode);
        using (var error = await JsonDocument.ParseAsync(await noAck.Content.ReadAsStreamAsync()))
            Assert.Equal(
                "DOCUMENT_WARNINGS_ACKNOWLEDGEMENT_REQUIRED",
                error.RootElement.GetProperty("code").GetString());

        using var submitted = await Submit(client, applicationId, confirmed: true, acknowledgeWarnings: true);
        Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);

        using var readDocuments = await client.GetAsync($"/api/applications/{applicationId}/documents");
        Assert.Equal(HttpStatusCode.OK, readDocuments.StatusCode);
        using var uploadAfter = await client.PostAsync(
            $"/api/applications/{applicationId}/documents",
            TxtForm("Synthetic additional document"));
        Assert.Equal(HttpStatusCode.Conflict, uploadAfter.StatusCode);
        using var analyzeAfter = await client.PostAsync(
            $"/api/applications/{applicationId}/documents/{documentId}/analyze",
            content: null);
        Assert.Equal(HttpStatusCode.Conflict, analyzeAfter.StatusCode);
    }

    private async Task<HttpClient> AuthenticatedClient(string userId) =>
        await TestAuthentication.CreateClientAsUserAsync(factory, userId);

    private static async Task<Guid> CreateApplication(HttpClient client)
    {
        using var response = await client.PostAsync("/api/applications", content: null);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<Guid> CreateCompleteApplication(HttpClient client)
    {
        var id = await CreateApplication(client);
        using var personal = await client.PutAsJsonAsync(
            $"/api/applications/{id}/personal-info",
            PersonalInfo("Jane"));
        Assert.Equal(HttpStatusCode.OK, personal.StatusCode);
        using var employment = await client.PutAsJsonAsync(
            $"/api/applications/{id}/employment",
            new { employmentType = "Employed", monthlyNetIncome = 2500, otherMonthlyIncome = 0 });
        Assert.Equal(HttpStatusCode.OK, employment.StatusCode);
        using var financial = await client.PutAsJsonAsync(
            $"/api/applications/{id}/financial-info",
            new { existingLoanPayments = 180, creditCardLimits = 0 });
        Assert.Equal(HttpStatusCode.OK, financial.StatusCode);
        using var property = await client.PutAsJsonAsync(
            $"/api/applications/{id}/property",
            new { propertyType = "Apartment", location = "Tallinn", propertyPrice = 200000, downPayment = 30000 });
        Assert.Equal(HttpStatusCode.OK, property.StatusCode);
        return id;
    }

    private static object PersonalInfo(string firstName) => new
    {
        firstName,
        lastName = "Doe",
        birthDate = "1990-01-01",
        email = "jane@example.test",
        phone = "55512345",
        maritalStatus = "single",
        dependants = 0
    };

    private static async Task<JsonDocument> GenerateOffers(HttpClient client, Guid applicationId)
    {
        using var response = await client.PostAsync(
            $"/api/applications/{applicationId}/offers",
            content: null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
    }

    private static async Task<JsonDocument> GetOffers(HttpClient client, Guid applicationId)
    {
        using var response = await client.GetAsync($"/api/applications/{applicationId}/offers");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
    }

    private static Task<HttpResponseMessage> SelectOffer(
        HttpClient client,
        Guid applicationId,
        Guid offerId) =>
        client.PutAsJsonAsync(
            $"/api/applications/{applicationId}/selected-offer",
            new { offerId });

    private static async Task<JsonDocument> GetApplication(HttpClient client, Guid applicationId)
    {
        using var response = await client.GetAsync($"/api/applications/{applicationId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
    }

    private static Task<HttpResponseMessage> Submit(
        HttpClient client,
        Guid applicationId,
        bool confirmed,
        bool acknowledgeWarnings = false) =>
        client.PostAsJsonAsync(
            $"/api/applications/{applicationId}/submit",
            new { confirmed, acknowledgeDocumentWarnings = acknowledgeWarnings });

    private static async Task<Guid> UploadTxt(HttpClient client, Guid applicationId, string text)
    {
        using var response = await client.PostAsync(
            $"/api/applications/{applicationId}/documents",
            TxtForm(text));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        return json.RootElement.GetProperty("documentId").GetGuid();
    }

    private static MultipartFormDataContent TxtForm(string text)
    {
        var form = new MultipartFormDataContent();
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(text));
        content.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        form.Add(content, "file", "synthetic.txt");
        return form;
    }
}
