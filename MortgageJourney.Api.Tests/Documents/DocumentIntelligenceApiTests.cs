using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class DocumentIntelligenceApiTests(DocumentApiFactory factory)
    : IClassFixture<DocumentApiFactory>
{
    [Fact]
    public async Task UploadTxtAnalyzeAndRetrieve_LeavesApplicationUnchangedAndReturnsEvidence()
    {
        using var client = await AuthenticatedClient("test-user-a");
        var applicationId = await CreateApplication(client);
        await SetMonthlyIncome(client, applicationId, 3500m);
        await SetPersonalName(client, applicationId, "jANE", " Doe ");

        var documentId = await UploadTxt(
            client,
            applicationId,
            "Payslip for Jane Doe, Fictional Employer. May 2026. 3500 EUR monthly.");
        using var metadata = await client.GetAsync(
            $"/api/applications/{applicationId}/documents/{documentId}");
        Assert.Equal(HttpStatusCode.OK, metadata.StatusCode);

        using var analysisResponse = await client.PostAsync(
            $"/api/applications/{applicationId}/documents/{documentId}/analyze",
            content: null);

        Assert.Equal(HttpStatusCode.OK, analysisResponse.StatusCode);
        using var analysis = await JsonDocument.ParseAsync(await analysisResponse.Content.ReadAsStreamAsync());
        var root = analysis.RootElement;
        Assert.Equal(documentId, root.GetProperty("documentId").GetGuid());
        Assert.Equal("payslip", root.GetProperty("documentType").GetString());
        Assert.Equal("completed", root.GetProperty("analysisStatus").GetString());
        Assert.Equal(
            "Jane Doe",
            root.GetProperty("extractedFields").GetProperty("employeeName").GetProperty("value").GetString());
        Assert.True(root.GetProperty("extractedFields").GetProperty("netIncome").GetProperty("isReliable").GetBoolean());
        Assert.Equal(
            "match",
            root.GetProperty("comparisonResults").EnumerateArray()
                .Single(item => item.GetProperty("fieldPath").GetString() == "employmentInfo.monthlyNetIncome")
                .GetProperty("status").GetString());
        Assert.DoesNotContain(
            root.GetProperty("suggestedChanges").EnumerateArray(),
            change => change.GetProperty("fieldPath").GetString() == "employmentInfo.monthlyNetIncome");
        Assert.Contains(
            "not verified",
            root.GetProperty("warnings").EnumerateArray().First().GetString(),
            StringComparison.OrdinalIgnoreCase);

        using var after = await client.GetAsync($"/api/applications/{applicationId}");
        using var app = await JsonDocument.ParseAsync(await after.Content.ReadAsStreamAsync());
        Assert.Equal(
            3500m,
            app.RootElement.GetProperty("employmentInfo").GetProperty("monthlyNetIncome").GetDecimal());
        using var list = await client.GetAsync($"/api/applications/{applicationId}/documents");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using var listed = await JsonDocument.ParseAsync(await list.Content.ReadAsStreamAsync());
        Assert.Equal(documentId, listed.RootElement[0].GetProperty("documentId").GetGuid());
    }

    [Fact]
    public async Task UploadPdfExtractsTextAndRejectsScannedPdf()
    {
        using var client = await AuthenticatedClient("test-user-a");
        var applicationId = await CreateApplication(client);
        using var form = new MultipartFormDataContent();
        var pdf = new ByteArrayContent(SyntheticPdf.Create("Synthetic salary statement 3500 EUR monthly."));
        pdf.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(pdf, "file", "ignored-name.txt");
        using var upload = await client.PostAsync(
            $"/api/applications/{applicationId}/documents",
            form);

        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        using var uploaded = await JsonDocument.ParseAsync(await upload.Content.ReadAsStreamAsync());
        var uploadedId = uploaded.RootElement.GetProperty("documentId").GetGuid();
        using var analyze = await client.PostAsync(
            $"/api/applications/{applicationId}/documents/{uploadedId}/analyze",
            content: null);
        Assert.Equal(HttpStatusCode.OK, analyze.StatusCode);
        Assert.Contains("Synthetic salary statement", factory.Model.LastDocumentText, StringComparison.Ordinal);

        using var scanned = new MultipartFormDataContent();
        var scannedPdf = new ByteArrayContent(SyntheticPdf.Create(null));
        scannedPdf.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        scanned.Add(scannedPdf, "file", "scan.pdf");
        using var rejected = await client.PostAsync(
            $"/api/applications/{applicationId}/documents",
            scanned);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        using var error = await JsonDocument.ParseAsync(await rejected.Content.ReadAsStreamAsync());
        Assert.Equal("DOCUMENT_TEXT_UNAVAILABLE", error.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task UploadRejectsUnsupportedTypeAndOversizedDocument()
    {
        using var client = await AuthenticatedClient("test-user-a");
        var applicationId = await CreateApplication(client);

        using var unsupportedForm = new MultipartFormDataContent();
        var unsupported = new ByteArrayContent([1, 2, 3]);
        unsupported.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        unsupportedForm.Add(unsupported, "file", "not-trusted.txt");
        using var unsupportedResponse = await client.PostAsync(
            $"/api/applications/{applicationId}/documents",
            unsupportedForm);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unsupportedResponse.StatusCode);

        using var invalidSignatureForm = CreateTxtForm("%PDF-not-a-pdf");
        using var invalidSignature = await client.PostAsync(
            $"/api/applications/{applicationId}/documents",
            invalidSignatureForm);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalidSignature.StatusCode);
        using var signatureError = await JsonDocument.ParseAsync(await invalidSignature.Content.ReadAsStreamAsync());
        Assert.Equal("DOCUMENT_FORMAT_INVALID", signatureError.RootElement.GetProperty("code").GetString());

        using var largeForm = new MultipartFormDataContent();
        var large = new ByteArrayContent(new byte[5 * 1024 * 1024 + 1]);
        large.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        largeForm.Add(large, "file", "large.txt");
        using var largeResponse = await client.PostAsync(
            $"/api/applications/{applicationId}/documents",
            largeForm);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, largeResponse.StatusCode);
        using var error = await JsonDocument.ParseAsync(await largeResponse.Content.ReadAsStreamAsync());
        Assert.Equal("DOCUMENT_SIZE_INVALID", error.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task DocumentRoutesRequireAuthenticationAndHideForeignDocuments()
    {
        using var userA = await AuthenticatedClient("test-user-a");
        using var userB = await AuthenticatedClient("test-user-b");
        using var anonymous = factory.CreateClient();
        var applicationA = await CreateApplication(userA);
        var documentId = await UploadTxt(userA, applicationA, "Synthetic payslip 3500 EUR monthly.");
        var applicationB = await CreateApplication(userB);

        using var unauthenticatedUpload = await anonymous.PostAsync(
            $"/api/applications/{applicationA}/documents",
            new MultipartFormDataContent());
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticatedUpload.StatusCode);
        using var unauthenticatedList = await anonymous.GetAsync(
            $"/api/applications/{applicationA}/documents");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticatedList.StatusCode);
        using var unauthenticatedDetail = await anonymous.GetAsync(
            $"/api/applications/{applicationA}/documents/{documentId}");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticatedDetail.StatusCode);
        using var unauthenticatedAnalyze = await anonymous.PostAsync(
            $"/api/applications/{applicationA}/documents/{documentId}/analyze",
            content: null);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticatedAnalyze.StatusCode);

        using var foreignList = await userB.GetAsync(
            $"/api/applications/{applicationA}/documents");
        Assert.Equal(HttpStatusCode.NotFound, foreignList.StatusCode);
        using var foreignDetail = await userB.GetAsync(
            $"/api/applications/{applicationA}/documents/{documentId}");
        Assert.Equal(HttpStatusCode.NotFound, foreignDetail.StatusCode);
        using var foreignAnalyze = await userB.PostAsync(
            $"/api/applications/{applicationA}/documents/{documentId}/analyze",
            content: null);
        Assert.Equal(HttpStatusCode.NotFound, foreignAnalyze.StatusCode);
        using var wrongApplication = await userB.GetAsync(
            $"/api/applications/{applicationB}/documents/{documentId}");
        Assert.Equal(HttpStatusCode.NotFound, wrongApplication.StatusCode);
        using var foreignUploadForm = CreateTxtForm("not allowed");
        using var foreignUpload = await userB.PostAsync(
            $"/api/applications/{applicationA}/documents",
            foreignUploadForm);
        Assert.Equal(HttpStatusCode.NotFound, foreignUpload.StatusCode);
    }

    [Fact]
    public async Task DifferentMonthlyAmountAndWeeklyPeriodAreNotSilentlyNormalized()
    {
        using var client = await AuthenticatedClient("test-user-a");
        var applicationId = await CreateApplication(client);
        await SetMonthlyIncome(client, applicationId, 3500m);
        await SetPersonalName(client, applicationId, "Jane", "Doe");

        var mismatchId = await UploadTxt(
            client,
            applicationId,
            "Jane Doe INCOME_4000 4000 EUR monthly synthetic payslip");
        using var mismatchResponse = await client.PostAsync(
            $"/api/applications/{applicationId}/documents/{mismatchId}/analyze",
            content: null);
        using var mismatch = await JsonDocument.ParseAsync(await mismatchResponse.Content.ReadAsStreamAsync());
        var comparisons = mismatch.RootElement.GetProperty("comparisonResults").EnumerateArray().ToArray();
        Assert.Equal(
            "mismatch",
            comparisons.Single(item => item.GetProperty("fieldPath").GetString() == "employmentInfo.monthlyNetIncome")
                .GetProperty("status").GetString());
        Assert.Contains(
            mismatch.RootElement.GetProperty("suggestedChanges").EnumerateArray(),
            change => change.GetProperty("fieldPath").GetString() == "employmentInfo.monthlyNetIncome");

        var weeklyId = await UploadTxt(client, applicationId, "WEEKLY_INCOME 3500 EUR weekly synthetic payslip");
        using var weeklyResponse = await client.PostAsync(
            $"/api/applications/{applicationId}/documents/{weeklyId}/analyze",
            content: null);
        using var weekly = await JsonDocument.ParseAsync(await weeklyResponse.Content.ReadAsStreamAsync());
        Assert.Equal(
            "period_mismatch",
            weekly.RootElement.GetProperty("comparisonResults").EnumerateArray()
                .Single(item => item.GetProperty("fieldPath").GetString() == "employmentInfo.monthlyNetIncome")
                .GetProperty("status").GetString());
        Assert.DoesNotContain(
            weekly.RootElement.GetProperty("suggestedChanges").EnumerateArray(),
            change => change.GetProperty("fieldPath").GetString() == "employmentInfo.monthlyNetIncome");
    }

    [Fact]
    public async Task EstonianAndEnglishEuroPeriodsAreComparedWithoutChangingExtractedText()
    {
        using var client = await AuthenticatedClient("test-user-a");
        var applicationId = await CreateApplication(client);
        await SetMonthlyIncome(client, applicationId, 3500m);
        await SetPersonalName(client, applicationId, "Jane", "Doe");

        foreach (var (marker, evidence, currency, period) in new[]
             {
                 ("ESTONIAN_EURO_KUUS", "2950 € kuus", "€", "kuus"),
                 ("ESTONIAN_EUR_MONTHLY", "2950 EUR monthly", "EUR", "monthly")
             })
        {
            var documentId = await UploadTxt(
                client,
                applicationId,
                $"Jane Doe {marker} {evidence} " +
                (marker == "ESTONIAN_EURO_KUUS" ? "Netosissetulek." : "Net income."));
            using var response = await client.PostAsync(
                $"/api/applications/{applicationId}/documents/{documentId}/analyze",
                content: null);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var analysis = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
            var root = analysis.RootElement;
            var extractedIncome = root.GetProperty("extractedFields").GetProperty("netIncome");
            Assert.Equal(currency, extractedIncome.GetProperty("currency").GetString());
            Assert.Equal(period, extractedIncome.GetProperty("period").GetString());
            Assert.Equal(evidence, extractedIncome.GetProperty("sourceEvidence").GetString());
            var comparison = root.GetProperty("comparisonResults").EnumerateArray()
                .Single(item => item.GetProperty("fieldPath").GetString() == "employmentInfo.monthlyNetIncome");
            Assert.Equal("mismatch", comparison.GetProperty("status").GetString());
            Assert.Contains("EUR", comparison.GetProperty("explanation").GetString()!);
            Assert.Contains(
                root.GetProperty("suggestedChanges").EnumerateArray(),
                change => change.GetProperty("fieldPath").GetString() == "employmentInfo.monthlyNetIncome");
        }
    }

    [Fact]
    public async Task WeeklyAnnualAndUnknownPeriodsAreNeverTreatedAsMonthly()
    {
        using var client = await AuthenticatedClient("test-user-a");
        var applicationId = await CreateApplication(client);
        await SetMonthlyIncome(client, applicationId, 3500m);
        await SetPersonalName(client, applicationId, "Jane", "Doe");

        foreach (var (marker, period, expectedStatus) in new[]
             {
                 ("WEEKLY_INCOME", "weekly", "period_mismatch"),
                 ("ANNUAL_INCOME", "annual", "period_mismatch"),
                 ("UNKNOWN_PERIOD", "per pay cycle", "inconclusive")
             })
        {
            var documentId = await UploadTxt(
                client,
                applicationId,
                $"Jane Doe {marker} 3500 EUR {period} synthetic payslip");
            using var response = await client.PostAsync(
                $"/api/applications/{applicationId}/documents/{documentId}/analyze",
                content: null);
            using var analysis = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
            var comparison = analysis.RootElement.GetProperty("comparisonResults").EnumerateArray()
                .Single(item => item.GetProperty("fieldPath").GetString() == "employmentInfo.monthlyNetIncome");
            Assert.Equal(expectedStatus, comparison.GetProperty("status").GetString());
            Assert.DoesNotContain(
                analysis.RootElement.GetProperty("suggestedChanges").EnumerateArray(),
                change => change.GetProperty("fieldPath").GetString() == "employmentInfo.monthlyNetIncome");
        }
    }

    [Fact]
    public async Task ConflictingApplicantNameProducesWarningAndSuppressesAllSuggestions()
    {
        using var client = await AuthenticatedClient("test-user-a");
        var applicationId = await CreateApplication(client);
        await SetMonthlyIncome(client, applicationId, 3500m);
        await SetPersonalName(client, applicationId, "Jane", "Doe");
        var documentId = await UploadTxt(
            client,
            applicationId,
            "IDENTITY_MISMATCH Mari Näidis Netosissetulek: 2950 € kuus ESTONIAN_EURO_KUUS.");

        using var response = await client.PostAsync(
            $"/api/applications/{applicationId}/documents/{documentId}/analyze",
            content: null);
        using var analysis = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var root = analysis.RootElement;
        Assert.Equal(
            "mismatch",
            root.GetProperty("comparisonResults").EnumerateArray()
                .Single(item => item.GetProperty("fieldPath").GetString() == "personalInfo")
                .GetProperty("status").GetString());
        Assert.Contains(
            root.GetProperty("warnings").EnumerateArray(),
            warning => warning.GetString()!.Contains("nimi ei ühti", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(root.GetProperty("suggestedChanges").EnumerateArray());
    }

    [Fact]
    public async Task CorrectedApplicantNameRechecksCachedEvidenceWithoutRerunningAi()
    {
        using var client = await AuthenticatedClient("test-user-a");
        var applicationId = await CreateApplication(client);
        await SetMonthlyIncome(client, applicationId, 5000m);
        await SetPersonalName(client, applicationId, "Jane", "Doee");
        var documentId = await UploadTxt(
            client,
            applicationId,
            "Jane Doe 3500 EUR monthly synthetic payslip.");
        var url = $"/api/applications/{applicationId}/documents/{documentId}/analyze";

        using var original = await client.PostAsync(url, null);
        original.EnsureSuccessStatusCode();
        using var initial = await JsonDocument.ParseAsync(await original.Content.ReadAsStreamAsync());
        Assert.Empty(initial.RootElement.GetProperty("suggestedChanges").EnumerateArray());
        var callsAfterExtraction = factory.Model.AnalysisCallCount;

        // A user explicitly corrects their OWN application name; document text
        // is never allowed to silently overwrite an authenticated identity.
        await SetPersonalName(client, applicationId, "Jane", "Doe");
        using var corrected = await client.PostAsync(url, null);
        corrected.EnsureSuccessStatusCode();
        using var rechecked = await JsonDocument.ParseAsync(await corrected.Content.ReadAsStreamAsync());
        Assert.Equal(callsAfterExtraction, factory.Model.AnalysisCallCount);
        Assert.Equal("match", rechecked.RootElement.GetProperty("comparisonResults")
            .EnumerateArray().Single(item => item.GetProperty("fieldPath").GetString() == "personalInfo")
            .GetProperty("status").GetString());
        Assert.Contains(rechecked.RootElement.GetProperty("suggestedChanges").EnumerateArray(),
            change => change.GetProperty("suggestedValue").GetString() == "3500");
        // The updated comparison also persists for the document detail API.
        using var detail = await client.GetAsync(
            $"/api/applications/{applicationId}/documents/{documentId}");
        detail.EnsureSuccessStatusCode();
        using var state = await JsonDocument.ParseAsync(await detail.Content.ReadAsStreamAsync());
        Assert.Equal("match", state.RootElement.GetProperty("analysis")
            .GetProperty("comparisonResults").EnumerateArray()
            .Single(item => item.GetProperty("fieldPath").GetString() == "personalInfo")
            .GetProperty("status").GetString());

        await SetMonthlyIncome(client, applicationId, 3500m);
        using var incomeFixed = await client.PostAsync(url, null);
        incomeFixed.EnsureSuccessStatusCode();
        using var incomeRechecked = await JsonDocument.ParseAsync(await incomeFixed.Content.ReadAsStreamAsync());
        Assert.Equal("match", incomeRechecked.RootElement.GetProperty("comparisonResults")
            .EnumerateArray().Single(item => item.GetProperty("fieldPath").GetString() == "employmentInfo.monthlyNetIncome")
            .GetProperty("status").GetString());
        Assert.Empty(incomeRechecked.RootElement.GetProperty("suggestedChanges").EnumerateArray());
        Assert.Equal(callsAfterExtraction, factory.Model.AnalysisCallCount);
    }

    [Fact]
    public async Task SalaryCertificateTitleIsNotEnoughToClassifyAsPayslip()
    {
        using var client = await AuthenticatedClient("test-user-a");
        var applicationId = await CreateApplication(client);
        var documentId = await UploadTxt(
            client,
            applicationId,
            "PALGATÕEND. Tööandja kinnitab töötaja töösuhet alates maist 2026.");

        using var response = await client.PostAsync(
            $"/api/applications/{applicationId}/documents/{documentId}/analyze",
            content: null);
        using var analysis = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());

        Assert.Equal(
            "employment_confirmation",
            analysis.RootElement.GetProperty("documentType").GetString());
    }

    [Fact]
    public async Task MissingUncertainUnsupportedMalformedAndProviderFailureAreSafe()
    {
        using var client = await AuthenticatedClient("test-user-a");
        var applicationId = await CreateApplication(client);

        var missingId = await UploadTxt(client, applicationId, "NAME_MISSING synthetic payslip");
        using var missingResponse = await client.PostAsync(
            $"/api/applications/{applicationId}/documents/{missingId}/analyze",
            content: null);
        using var missing = await JsonDocument.ParseAsync(await missingResponse.Content.ReadAsStreamAsync());
        Assert.Null(missing.RootElement.GetProperty("extractedFields")
            .GetProperty("employeeName").GetProperty("value").GetString());
        Assert.False(missing.RootElement.GetProperty("extractedFields")
            .GetProperty("employeeName").GetProperty("isReliable").GetBoolean());

        var uncertainId = await UploadTxt(client, applicationId, "UNCERTAIN_EVIDENCE synthetic payslip");
        using var uncertainResponse = await client.PostAsync(
            $"/api/applications/{applicationId}/documents/{uncertainId}/analyze",
            content: null);
        using var uncertain = await JsonDocument.ParseAsync(await uncertainResponse.Content.ReadAsStreamAsync());
        Assert.False(uncertain.RootElement.GetProperty("extractedFields")
            .GetProperty("employeeName").GetProperty("isReliable").GetBoolean());
        Assert.Null(uncertain.RootElement.GetProperty("extractedFields")
            .GetProperty("employeeName").GetProperty("sourceEvidence").GetString());

        var unsupportedId = await UploadTxt(client, applicationId, "UNSUPPORTED_DOC");
        using var unsupportedResponse = await client.PostAsync(
            $"/api/applications/{applicationId}/documents/{unsupportedId}/analyze",
            content: null);
        using var unsupported = await JsonDocument.ParseAsync(await unsupportedResponse.Content.ReadAsStreamAsync());
        Assert.Equal("unsupported_document", unsupported.RootElement.GetProperty("analysisStatus").GetString());

        var malformedId = await UploadTxt(client, applicationId, "MALFORMED_OUTPUT");
        using var malformedResponse = await client.PostAsync(
            $"/api/applications/{applicationId}/documents/{malformedId}/analyze",
            content: null);
        Assert.Equal(HttpStatusCode.BadGateway, malformedResponse.StatusCode);
        using var malformed = await JsonDocument.ParseAsync(await malformedResponse.Content.ReadAsStreamAsync());
        Assert.Equal("DOCUMENT_AI_INVALID_RESPONSE", malformed.RootElement.GetProperty("code").GetString());

        var incompleteOutputId = await UploadTxt(client, applicationId, "MISSING_REQUIRED_OUTPUT");
        using var incompleteOutput = await client.PostAsync(
            $"/api/applications/{applicationId}/documents/{incompleteOutputId}/analyze",
            content: null);
        Assert.Equal(HttpStatusCode.BadGateway, incompleteOutput.StatusCode);

        var providerFailureId = await UploadTxt(client, applicationId, "PROVIDER_FAILURE");
        using var providerFailure = await client.PostAsync(
            $"/api/applications/{applicationId}/documents/{providerFailureId}/analyze",
            content: null);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, providerFailure.StatusCode);
        using var unavailable = await JsonDocument.ParseAsync(await providerFailure.Content.ReadAsStreamAsync());
        Assert.Equal("DOCUMENT_AI_UNAVAILABLE", unavailable.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task AnalysisIsIdempotent()
    {
        using var client = await AuthenticatedClient("test-user-a");
        var applicationId = await CreateApplication(client);
        var documentId = await UploadTxt(client, applicationId, "Synthetic payslip 3500 EUR monthly.");

        using var first = await client.PostAsync(
            $"/api/applications/{applicationId}/documents/{documentId}/analyze",
            content: null);
        using var second = await client.PostAsync(
            $"/api/applications/{applicationId}/documents/{documentId}/analyze",
            content: null);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        using var firstJson = await JsonDocument.ParseAsync(await first.Content.ReadAsStreamAsync());
        using var secondJson = await JsonDocument.ParseAsync(await second.Content.ReadAsStreamAsync());
        Assert.Equal(
            firstJson.RootElement.GetProperty("analysisStatus").GetString(),
            secondJson.RootElement.GetProperty("analysisStatus").GetString());
    }

    [Fact]
    public async Task MissingOpenAiConfigurationReturnsSafeProviderError()
    {
        var model = new OpenAIDocumentIntelligenceModelClient(
            Options.Create(new MortgageGuidanceOptions { ApiKey = null }));

        var exception = await Assert.ThrowsAsync<DocumentIntelligenceProviderException>(
            () => model.AnalyzeAsync("synthetic document text", CancellationToken.None));

        Assert.Equal("DOCUMENT_AI_NOT_CONFIGURED", exception.ErrorCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (HttpStatusCode)exception.HttpStatusCode);
        Assert.DoesNotContain("synthetic", exception.Message, StringComparison.OrdinalIgnoreCase);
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

    private static async Task SetMonthlyIncome(
        HttpClient client,
        Guid applicationId,
        decimal monthlyIncome)
    {
        using var response = await client.PutAsJsonAsync(
            $"/api/applications/{applicationId}/employment",
            new EmploymentInfoRequest
            {
                EmploymentType = "Employed",
                MonthlyNetIncome = monthlyIncome,
                OtherMonthlyIncome = 0m
            });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task SetPersonalName(
        HttpClient client,
        Guid applicationId,
        string firstName,
        string lastName)
    {
        using var response = await client.PutAsJsonAsync(
            $"/api/applications/{applicationId}/personal-info",
            new PersonalInfoRequest
            {
                FirstName = firstName,
                LastName = lastName,
                BirthDate = new DateOnly(1990, 1, 1),
                Email = "jane@example.test",
                Phone = "55512345",
                MaritalStatus = "single",
                Dependants = 0
            });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static MultipartFormDataContent CreateTxtForm(string text)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(text));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        form.Add(file, "file", "not-used.txt");
        return form;
    }

    private static async Task<Guid> UploadTxt(
        HttpClient client,
        Guid applicationId,
        string text)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(text));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        form.Add(file, "file", "client-name-is-not-used.txt");
        using var response = await client.PostAsync(
            $"/api/applications/{applicationId}/documents",
            form);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        Assert.Equal("pending_analysis", json.RootElement.GetProperty("processingStatus").GetString());
        return json.RootElement.GetProperty("documentId").GetGuid();
    }
}
