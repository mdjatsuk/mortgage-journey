using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed class MortgageGuidanceToolExecutor(
    IMortgageScenarioService scenarioService,
    IKnowledgeService knowledgeService,
    IApplicationToolService? applicationTools = null,
    IApplicationReviewService? reviewService = null,
    ApplicationDocumentStore? documentStore = null) : IMortgageGuidanceToolExecutor
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public Task<string> ExecuteAsync(
        string toolName,
        string arguments,
        Guid? scenarioId,
        Guid? applicationId,
        string? userId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var document = ParseArguments(arguments);
        var root = document.RootElement;

        var output = toolName switch
        {
            "get_mortgage_scenario" => GetScenario(root, scenarioId),
            "get_scenario_offers" => GetOffers(root, scenarioId),
            "get_affordability_assessments" => GetAssessments(root, scenarioId),
            "search_mortgage_knowledge" => SearchKnowledge(root),
            "get_application_overview" => GetApplicationOverview(root, applicationId, userId),
            "get_application_offers" => GetApplicationOffers(root, applicationId, userId),
            "get_application_review" => GetApplicationReview(root, applicationId, userId),
            "get_application_document_analyses" => GetApplicationDocumentAnalyses(
                root,
                applicationId,
                userId),
            _ => throw new InvalidMortgageGuidanceToolCallException()
        };

        return Task.FromResult(JsonSerializer.Serialize(output, JsonOptions));
    }

    private object GetScenario(JsonElement arguments, Guid? scenarioId)
    {
        EnsureNoProperties(arguments);
        var details = GetScenarioDetails(scenarioId);
        var scenario = details.Scenario;
        return new
        {
            scenario.Id,
            scenario.PropertyPrice,
            scenario.DownPayment,
            scenario.LoanPeriodYears,
            scenario.MonthlyNetIncome,
            scenario.ExistingLoanPayments,
            scenario.OtherMonthlyIncome
        };
    }

    private object GetOffers(JsonElement arguments, Guid? scenarioId)
    {
        EnsureNoProperties(arguments);
        var details = GetScenarioDetails(scenarioId);
        return details.AssessedOffers
            .Select(item => MortgageOfferResponse.From(item.Offer))
            .ToArray();
    }

    private object GetAssessments(JsonElement arguments, Guid? scenarioId)
    {
        EnsureNoProperties(arguments);
        var details = GetScenarioDetails(scenarioId);
        return details.AssessedOffers
            .Select(item => new
            {
                item.Offer.Id,
                item.Offer.BankName,
                item.Assessment
            })
            .ToArray();
    }

    private object SearchKnowledge(JsonElement arguments)
    {
        EnsureOnlyProperties(arguments, "query");
        if (!arguments.TryGetProperty("query", out var query) ||
            query.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(query.GetString()) ||
            query.GetString()!.Length > 100)
        {
            throw new InvalidMortgageGuidanceToolCallException();
        }
        return knowledgeService.GetTopic(query.GetString()!) is { } article
            ? article
            : new { error = "No matching knowledge article was found." };
    }

    private object GetApplicationOverview(
        JsonElement arguments,
        Guid? applicationId,
        string? userId)
    {
        EnsureNoProperties(arguments);
        var application = GetApplication(applicationId, userId);
        var property = application.PropertyInfo;
        var selectedOffer = application.Offers.SingleOrDefault(offer =>
            offer.Id == application.SelectedOfferId);
        return new
        {
            application.Id,
            application.Status,
            application.LoanPeriodYears,
            monthlyNetIncome = application.EmploymentInfo.MonthlyNetIncome,
            otherMonthlyIncome = application.EmploymentInfo.OtherMonthlyIncome,
            existingLoanPayments = application.FinancialInfo.ExistingLoanPayments,
            property = new
            {
                property.PropertyType,
                property.Location,
                property.PropertyPrice,
                property.DownPayment,
                loanAmount = property.PropertyPrice is not null && property.DownPayment is not null
                    ? property.PropertyPrice - property.DownPayment
                    : null
            },
            selectedOffer = selectedOffer is null
                ? null
                : new
                {
                    selectedOffer.Id,
                    selectedOffer.BankName,
                    selectedOffer.TotalInterestRate,
                    selectedOffer.MonthlyPayment
                },
            recommendation = application.Recommendation is null
                ? null
                : new
                {
                    application.Recommendation.OfferId,
                    application.Recommendation.BankName,
                    application.Recommendation.Score,
                    application.Recommendation.ReasonCodes
                }
        };
    }

    private object GetApplicationOffers(
        JsonElement arguments,
        Guid? applicationId,
        string? userId)
    {
        EnsureNoProperties(arguments);
        var application = GetApplication(applicationId, userId);
        return new
        {
            application.SelectedOfferId,
            recommendedOfferId = application.Recommendation?.OfferId,
            offers = application.Offers.Select(offer => new
            {
                offer.Id,
                offer.BankName,
                offer.IsEligible,
                offer.LoanAmount,
                offer.TotalInterestRate,
                offer.MonthlyPayment,
                offer.TotalRepayment,
                offer.TotalInterestCost,
                offer.LoanPeriodYears,
                isSelected = offer.Id == application.SelectedOfferId,
                isRecommended = offer.Id == application.Recommendation?.OfferId,
                offer.Conditions
            }).ToArray()
        };
    }

    private object GetApplicationReview(
        JsonElement arguments,
        Guid? applicationId,
        string? userId)
    {
        EnsureNoProperties(arguments);
        var id = RequireApplicationContext(applicationId, userId);
        var review = reviewService?.GetReview(id, userId!)
            ?? throw new MortgageGuidanceApplicationNotFoundException();
        return new
        {
            review.Status,
            review.CanSubmit,
            review.MissingRequiredFields,
            review.BlockingIssues,
            review.Warnings
        };
    }

    private object GetApplicationDocumentAnalyses(
        JsonElement arguments,
        Guid? applicationId,
        string? userId)
    {
        EnsureNoProperties(arguments);
        var id = RequireApplicationContext(applicationId, userId);
        var application = GetApplication(applicationId, userId);
        var documents = documentStore?.ListForReview(id)
            ?? throw new InvalidMortgageGuidanceToolCallException();
        var reviewDocuments = ApplicationReviewService.GetDocumentReviewResponses(
                application,
                documents)
            .ToDictionary(document => document.DocumentId);
        var boundedDocuments = documents.TakeLast(MaximumApplicationDocuments).ToArray();
        return new
        {
            totalDocumentCount = documents.Count,
            hasMoreDocuments = documents.Count > boundedDocuments.Length,
            documents = boundedDocuments.Select(document =>
            {
                var metadata = document.Metadata;
                var analysis = document.Analysis;
                var review = reviewDocuments[metadata.DocumentId];
                var comparisons = analysis is null
                    ? Array.Empty<object>()
                    : analysis.ComparisonResults
                        .Select(comparison =>
                        {
                            if (comparison.FieldPath != "employmentInfo.monthlyNetIncome")
                            {
                                return (object)new
                                {
                                    comparison.FieldPath,
                                    comparison.Status
                                };
                            }

                            var hasApplicationIncome = decimal.TryParse(
                                comparison.ApplicationValue,
                                NumberStyles.AllowLeadingSign |
                                NumberStyles.AllowDecimalPoint,
                                CultureInfo.InvariantCulture,
                                out var applicationIncome);
                            var hasDocumentIncome = decimal.TryParse(
                                comparison.DocumentValue,
                                NumberStyles.AllowLeadingSign |
                                NumberStyles.AllowDecimalPoint,
                                CultureInfo.InvariantCulture,
                                out var documentIncome);
                            var isComparable =
                                comparison.Status is "match" or "mismatch" &&
                                analysis.ExtractedFields.NetIncome.IsReliable &&
                                analysis.ExtractedFields.NetIncome.Amount is not null &&
                                hasApplicationIncome &&
                                hasDocumentIncome;
                            var difference = isComparable
                                ? Math.Abs(applicationIncome - documentIncome)
                                : (decimal?)null;
                            var direction = !isComparable
                                ? null
                                : documentIncome < applicationIncome
                                    ? "document_lower_than_application"
                                    : documentIncome > applicationIncome
                                        ? "document_higher_than_application"
                                        : "equal";

                            return (object)new
                            {
                                comparison.FieldPath,
                                comparison.Status,
                                analysisIsStale = review.AnalysisIsStale,
                                valuesAreHistorical = review.AnalysisIsStale,
                                applicationMonthlyNetIncome = new
                                {
                                    amount = hasApplicationIncome
                                        ? applicationIncome
                                        : (decimal?)null,
                                    currency = isComparable ? "EUR" : null,
                                    period = isComparable ? "monthly" : null,
                                    isHistorical = review.AnalysisIsStale
                                },
                                extractedDocumentIncome = new
                                {
                                    analysis.ExtractedFields.NetIncome.Amount,
                                    analysis.ExtractedFields.NetIncome.Currency,
                                    analysis.ExtractedFields.NetIncome.Period,
                                    analysis.ExtractedFields.NetIncome.IsReliable,
                                    isHistorical = review.AnalysisIsStale
                                },
                                normalizedComparableCurrency = isComparable ? "EUR" : null,
                                normalizedComparablePeriod = isComparable ? "monthly" : null,
                                isComparable,
                                absoluteDifference = difference,
                                direction
                            };
                        })
                        .ToArray();
                return new
                {
                    metadata.DocumentId,
                    metadata.ProcessingStatus,
                    review.AnalysisStatus,
                    review.AnalysisIsStale,
                    income = analysis?.ExtractedFields.NetIncome is { } income
                        ? new
                        {
                            income.Amount,
                            income.Currency,
                            income.Period,
                            income.IsReliable
                        }
                        : null,
                    comparisons,
                    review.Warnings
                };
            }).ToArray()
        };
    }

        private MortgageApplication GetApplication(Guid? applicationId, string? userId)
        {
            var id = RequireApplicationContext(applicationId, userId);
            return applicationTools!.GetApplicationState(id, userId!)
                ?? throw new MortgageGuidanceApplicationNotFoundException();
        }

        private Guid RequireApplicationContext(Guid? applicationId, string? userId)
        {
            if (applicationId is not Guid id ||
                string.IsNullOrWhiteSpace(userId) ||
                applicationTools is null ||
                !applicationTools.IsOwnedBy(id, userId))
            {
                throw new MortgageGuidanceApplicationNotFoundException();
            }

            return id;
        }

    private MortgageScenarioDetails GetScenarioDetails(Guid? scenarioId)
    {
        if (scenarioId is not Guid id)
            throw new InvalidMortgageGuidanceToolCallException();

        return scenarioService.GetScenarioDetails(id)
            ?? throw new MortgageGuidanceScenarioNotFoundException();
    }

    private static JsonDocument ParseArguments(string arguments)
    {
        try
        {
            if (arguments.Length > 4096)
                throw new InvalidMortgageGuidanceToolCallException();
            var document = JsonDocument.Parse(
                arguments,
                new JsonDocumentOptions { MaxDepth = 8 });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                document.Dispose();
                throw new InvalidMortgageGuidanceToolCallException();
            }

            return document;
        }
        catch (JsonException)
        {
            throw new InvalidMortgageGuidanceToolCallException();
        }
    }

    private static void EnsureNoProperties(JsonElement arguments) =>
        EnsureOnlyProperties(arguments);

    private const int MaximumApplicationDocuments = 10;

    private static void EnsureOnlyProperties(JsonElement arguments, params string[] allowed)
    {
        var properties = arguments.EnumerateObject().ToArray();
        if (properties.Select(property => property.Name).Distinct(StringComparer.Ordinal).Count() !=
                properties.Length ||
            properties.Any(property =>
                !allowed.Contains(property.Name, StringComparer.Ordinal)))
        {
            throw new InvalidMortgageGuidanceToolCallException();
        }

    }
}

public interface IMortgageGuidanceToolExecutor
{
    Task<string> ExecuteAsync(
        string toolName,
        string arguments,
        Guid? scenarioId,
        Guid? applicationId,
        string? userId,
        CancellationToken cancellationToken);
}

public sealed class InvalidMortgageGuidanceToolCallException : Exception;

public sealed class MortgageGuidanceScenarioNotFoundException : Exception;

public sealed class MortgageGuidanceApplicationNotFoundException : Exception;
