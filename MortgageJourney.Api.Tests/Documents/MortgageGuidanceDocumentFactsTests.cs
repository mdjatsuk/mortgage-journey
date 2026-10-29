using System.Globalization;
using System.Text.Json;
using MortgageJourney.Api.BankAdapters;
using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;
using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class MortgageGuidanceDocumentFactsTests
{
    [Theory]
    [InlineData(2500, 2200, "mismatch", "document_lower_than_application", 300)]
    [InlineData(1900, 2200, "mismatch", "document_higher_than_application", 300)]
    [InlineData(2500, 2500, "match", "equal", 0)]
    public async Task GetDocumentAnalyses_EmitsExactComparableIncomeFacts(
        decimal applicationAmount,
        decimal documentAmount,
        string expectedStatus,
        string expectedDirection,
        decimal expectedDifference)
    {
        using var harness = new GuidanceDocumentFactsHarness(applicationAmount);
        harness.AddAnalysis(
            applicationAmount,
            documentAmount,
            expectedStatus,
            "EUR",
            "monthly",
            isReliable: true);

        using var result = await harness.ExecuteAsOwnerAsync();
        var comparison = IncomeComparison(result);

        Assert.Equal(expectedStatus, comparison.GetProperty("status").GetString());
        Assert.False(comparison.GetProperty("analysisIsStale").GetBoolean());
        Assert.False(comparison.GetProperty("valuesAreHistorical").GetBoolean());
        Assert.True(comparison.GetProperty("isComparable").GetBoolean());
        Assert.Equal("EUR", comparison.GetProperty("normalizedComparableCurrency").GetString());
        Assert.Equal("monthly", comparison.GetProperty("normalizedComparablePeriod").GetString());
        Assert.Equal(
            applicationAmount,
            comparison.GetProperty("applicationMonthlyNetIncome").GetProperty("amount").GetDecimal());
        Assert.Equal(
            documentAmount,
            comparison.GetProperty("extractedDocumentIncome").GetProperty("amount").GetDecimal());
        Assert.Equal(expectedDifference, comparison.GetProperty("absoluteDifference").GetDecimal());
        Assert.Equal(expectedDirection, comparison.GetProperty("direction").GetString());
        Assert.DoesNotContain("synthetic source text", result.RootElement.GetRawText());
        Assert.DoesNotContain("Synthetic source evidence", result.RootElement.GetRawText());
        Assert.False(
            comparison.GetProperty("extractedDocumentIncome")
                .TryGetProperty("sourceEvidence", out _));
    }

    [Fact]
    public async Task GetDocumentAnalyses_DoesNotCalculateDifferenceForMissingIncome()
    {
        using var harness = new GuidanceDocumentFactsHarness(2500m);
        harness.AddAnalysis(
            2500m,
            null,
            "inconclusive",
            null,
            null,
            isReliable: false);

        using var result = await harness.ExecuteAsOwnerAsync();
        var comparison = IncomeComparison(result);

        Assert.Equal("inconclusive", comparison.GetProperty("status").GetString());
        Assert.False(comparison.GetProperty("isComparable").GetBoolean());
        Assert.Equal(JsonValueKind.Null, comparison.GetProperty("absoluteDifference").ValueKind);
        Assert.Equal(JsonValueKind.Null, comparison.GetProperty("direction").ValueKind);
        Assert.Equal(
            JsonValueKind.Null,
            comparison.GetProperty("normalizedComparableCurrency").ValueKind);
        Assert.Equal(
            JsonValueKind.Null,
            comparison.GetProperty("normalizedComparablePeriod").ValueKind);
    }

    [Theory]
    [InlineData("period_mismatch", "EUR", "weekly")]
    [InlineData("currency_mismatch", "USD", "monthly")]
    [InlineData("inconclusive", "EUR", "unknown")]
    [InlineData("unsupported", "EUR", "monthly")]
    public async Task GetDocumentAnalyses_DoesNotCalculateDifferenceForIncomparableIncome(
        string status,
        string currency,
        string period)
    {
        using var harness = new GuidanceDocumentFactsHarness(2500m);
        harness.AddAnalysis(
            2500m,
            2200m,
            status,
            currency,
            period,
            isReliable: true);

        using var result = await harness.ExecuteAsOwnerAsync();
        var comparison = IncomeComparison(result);

        Assert.Equal(status, comparison.GetProperty("status").GetString());
        Assert.False(comparison.GetProperty("isComparable").GetBoolean());
        Assert.Equal(JsonValueKind.Null, comparison.GetProperty("absoluteDifference").ValueKind);
        Assert.Equal(JsonValueKind.Null, comparison.GetProperty("direction").ValueKind);
        Assert.Equal(JsonValueKind.Null, comparison.GetProperty("normalizedComparablePeriod").ValueKind);
    }

    [Fact]
    public async Task GetDocumentAnalyses_LabelsSavedComparisonAsHistoricalWhenApplicationChanges()
    {
        using var harness = new GuidanceDocumentFactsHarness(2500m);
        harness.AddAnalysis(
            2500m,
            2200m,
            "mismatch",
            "EUR",
            "monthly",
            isReliable: true);
        harness.UpdateApplicationIncome(1900m);

        using var result = await harness.ExecuteAsOwnerAsync();
        var document = result.RootElement.GetProperty("documents").EnumerateArray().Single();
        var comparison = IncomeComparison(result);

        Assert.True(document.GetProperty("analysisIsStale").GetBoolean());
        Assert.True(comparison.GetProperty("analysisIsStale").GetBoolean());
        Assert.True(comparison.GetProperty("valuesAreHistorical").GetBoolean());
        Assert.True(
            comparison.GetProperty("applicationMonthlyNetIncome")
                .GetProperty("isHistorical").GetBoolean());
        Assert.Equal(
            2500m,
            comparison.GetProperty("applicationMonthlyNetIncome").GetProperty("amount").GetDecimal());
        Assert.True(
            comparison.GetProperty("extractedDocumentIncome")
                .GetProperty("isHistorical").GetBoolean());
        Assert.Equal(300m, comparison.GetProperty("absoluteDifference").GetDecimal());
        Assert.Equal("document_lower_than_application", comparison.GetProperty("direction").GetString());
    }

    [Fact]
    public async Task GetDocumentAnalyses_DeniesForeignOwnerBeforeReturningDocumentData()
    {
        using var harness = new GuidanceDocumentFactsHarness(2500m);
        harness.AddAnalysis(2500m, 2200m, "mismatch", "EUR", "monthly", isReliable: true);

        await Assert.ThrowsAsync<MortgageGuidanceApplicationNotFoundException>(
            () => harness.ExecuteAsUserAsync("different-user"));
    }

    private static JsonElement IncomeComparison(JsonDocument result) =>
        result.RootElement.GetProperty("documents")
            .EnumerateArray()
            .Single()
            .GetProperty("comparisons")
            .EnumerateArray()
            .Single(item =>
                item.GetProperty("fieldPath").GetString() == "employmentInfo.monthlyNetIncome");

    private sealed class GuidanceDocumentFactsHarness : IDisposable
    {
        private const string OwnerId = "facts-test-owner";
        private readonly ApplicationDocumentStore _documents = new(TimeProvider.System);
        private readonly IApplicationService _applicationService;
        private readonly IApplicationToolService _applicationTools;
        private readonly Guid _applicationId;
        private Guid _documentId;

        public GuidanceDocumentFactsHarness(decimal applicationIncome)
        {
            var applicationStore = new ApplicationStore();
            var validation = new ValidationService();
            _applicationService = new ApplicationService(applicationStore, validation);
            var application = _applicationService.CreateApplication(OwnerId);
            _applicationId = application.Id;
            UpdateApplicationIncome(applicationIncome);

            var calculation = new MortgageCalculationService();
            var settings = new MockOfferSettings();
            IBankAdapter[] adapters =
            [
                new BankAAdapter(calculation, settings),
                new BankBAdapter(calculation, settings),
                new BankCAdapter(calculation, settings)
            ];
            _applicationTools = new ApplicationToolService(
                _applicationService,
                new OfferService(applicationStore, validation, adapters),
                new RecommendationService(applicationStore),
                new ScenarioSimulationService(applicationStore, validation, adapters),
                new ApplicationSummaryService(
                    applicationStore,
                    new ApplicationProgressService(validation)),
                new ApplicationSubmissionService(applicationStore, validation));
        }

        public void AddAnalysis(
            decimal? comparedApplicationIncome,
            decimal? documentIncome,
            string status,
            string? currency,
            string? period,
            bool isReliable)
        {
            var metadata = _documents.Create(
                _applicationId,
                new ExtractedDocumentText("text/plain", "synthetic source text"),
                21,
                DateTimeOffset.UtcNow);
            _documentId = metadata.DocumentId;
            var amount = documentIncome?.ToString(CultureInfo.InvariantCulture);
            var applicationValue = comparedApplicationIncome?.ToString(CultureInfo.InvariantCulture);
            _documents.CompleteAnalysis(
                _documentId,
                new DocumentAnalysisResponse(
                    _documentId,
                    "payslip",
                    "completed",
                    new DocumentExtractedFields(
                        new DocumentExtractedField(null, null, false),
                        new DocumentExtractedField(null, null, false),
                        new DocumentExtractedField(null, null, false),
                        new DocumentExtractedIncome(
                            documentIncome,
                            currency,
                            period,
                            "Synthetic source evidence",
                            isReliable)),
                    [
                        new DocumentFieldComparison(
                            "employmentInfo.monthlyNetIncome",
                            status,
                            applicationValue,
                            amount,
                            "Deterministic comparison result.")
                    ],
                    [],
                    []),
                "analysis_completed");
        }

        public void UpdateApplicationIncome(decimal? income)
        {
            var update = _applicationService.UpdateEmploymentInfo(
                _applicationId,
                new EmploymentInfoRequest
                {
                    EmploymentType = "Employed",
                    MonthlyNetIncome = income,
                    OtherMonthlyIncome = 0m
                });
            Assert.NotNull(update);
            Assert.True(update.Validation.IsValid);
        }

        public async Task<JsonDocument> ExecuteAsOwnerAsync() =>
            JsonDocument.Parse(await ExecuteAsUserAsync(OwnerId));

        public Task<string> ExecuteAsUserAsync(string userId) =>
            CreateExecutor().ExecuteAsync(
                "get_application_document_analyses",
                "{}",
                null,
                _applicationId,
                userId,
                CancellationToken.None);

        public void Dispose() => _documents.Dispose();

        private MortgageGuidanceToolExecutor CreateExecutor() =>
            new(
                new MortgageScenarioService(
                    new MortgageScenarioStore(),
                    new ScenarioValidationService(),
                    [],
                    new MortgageAffordabilityService(
                        new MortgageCalculationService(),
                        new ScenarioValidationService())),
                new StaticKnowledgeService(),
                _applicationTools,
                new ApplicationReviewService(
                    _applicationService,
                    new ValidationService(),
                    _documents),
                _documents);
    }
}
