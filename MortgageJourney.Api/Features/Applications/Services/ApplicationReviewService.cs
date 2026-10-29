using System.Globalization;
using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed class ApplicationReviewService(
    IApplicationService applicationService,
    IValidationService validationService,
    ApplicationDocumentStore documentStore) : IApplicationReviewService
{
    public ApplicationReviewResponse? GetReview(Guid applicationId, string ownerUserId)
    {
        var application = applicationService.GetApplication(applicationId);
        if (application is null ||
            !string.Equals(application.OwnerUserId, ownerUserId, StringComparison.Ordinal))
        {
            return null;
        }

        var validation = validationService.Validate(application);
        var documents = GetDocumentReviewResponses(application, documentStore.ListForReview(applicationId));
        var blockingIssues = validation.Issues
            .Select(issue => new ApplicationReviewIssue(issue.Code, issue.Field, issue.Message))
            .ToList();

        if (application.Offers.Count == 0)
        {
            blockingIssues.Add(new ApplicationReviewIssue(
                "OFFERS_REQUIRED",
                "offers",
                "Generate a current simulated offer set before submitting."));
        }

        var selectedOffer = application.Offers.SingleOrDefault(offer =>
            offer.Id == application.SelectedOfferId && offer.IsEligible);
        if (application.SelectedOfferId is null)
        {
            blockingIssues.Add(new ApplicationReviewIssue(
                "OFFER_SELECTION_REQUIRED",
                "selectedOfferId",
                "Select an eligible simulated offer before submitting."));
        }
        else if (selectedOffer is null)
        {
            blockingIssues.Add(new ApplicationReviewIssue(
                "SELECTED_OFFER_INVALID",
                "selectedOfferId",
                "The selected offer is no longer eligible in the current offer set."));
        }

        if (application.Status == ApplicationStatus.Submitted)
        {
            blockingIssues.Add(new ApplicationReviewIssue(
                "APPLICATION_ALREADY_SUBMITTED",
                "status",
                "This application has already been submitted."));
        }
        else if (application.Status != ApplicationStatus.OffersGenerated)
        {
            blockingIssues.Add(new ApplicationReviewIssue(
                "APPLICATION_NOT_READY",
                "status",
                "The application must have a current generated offer set before submission."));
        }

        var property = application.PropertyInfo;
        var loanAmount = property.PropertyPrice is not null && property.DownPayment is not null
            ? property.PropertyPrice - property.DownPayment
            : null;
        return new ApplicationReviewResponse(
            application.Id,
            application.Status,
            new PersonalInfoResponse(
                application.PersonalInfo.FirstName,
                application.PersonalInfo.LastName,
                application.PersonalInfo.BirthDate,
                application.PersonalInfo.Email,
                application.PersonalInfo.Phone,
                application.PersonalInfo.MaritalStatus,
                application.PersonalInfo.Dependants),
            new EmploymentInfoResponse(
                application.EmploymentInfo.EmploymentType,
                application.EmploymentInfo.MonthlyNetIncome,
                application.EmploymentInfo.OtherMonthlyIncome),
            new FinancialInfoResponse(
                application.FinancialInfo.ExistingLoanPayments,
                application.FinancialInfo.CreditCardLimits),
            new PropertyInfoResponse(
                property.PropertyType,
                property.Location,
                property.PropertyPrice,
                property.DownPayment),
            loanAmount,
            application.LoanPeriodYears,
            application.Offers.Select(MortgageOfferResponse.From).ToArray(),
            application.Recommendation is null
                ? null
                : MortgageRecommendationResponse.From(application.Recommendation),
            application.SelectedOfferId,
            selectedOffer is null ? null : MortgageOfferResponse.From(selectedOffer),
            documents,
            validation.Issues,
            validation.Issues
                .Where(issue => issue.Code.StartsWith("MISSING_", StringComparison.Ordinal))
                .Select(issue => issue.Field)
                .Distinct(StringComparer.Ordinal)
                .ToArray(),
            blockingIssues.Count == 0,
            blockingIssues,
            documents.SelectMany(document => document.Warnings)
                .Distinct(StringComparer.Ordinal)
                .ToArray());
    }

    internal static IReadOnlyList<ApplicationReviewDocumentResponse> GetDocumentReviewResponses(
        MortgageApplication application,
        IReadOnlyList<ApplicationDocumentReviewData> documents) =>
        documents.Select(document =>
        {
            var analysis = document.Analysis;
            var isStale = analysis is not null && IsAnalysisStale(application, analysis);
            IReadOnlyList<string> warnings = analysis is null
                ? []
                : GetAnalysisWarnings(analysis, isStale);
            return new ApplicationReviewDocumentResponse(
                document.Metadata.DocumentId,
                document.Metadata.MediaType,
                document.Metadata.SizeBytes,
                document.Metadata.UploadedAt,
                document.Metadata.ProcessingStatus,
                analysis?.AnalysisStatus,
                isStale,
                warnings);
        }).ToArray();

    internal static IReadOnlyList<string> GetDocumentWarnings(
        MortgageApplication application,
        IReadOnlyList<ApplicationDocumentReviewData> documents) =>
        GetDocumentReviewResponses(application, documents)
            .SelectMany(document => document.Warnings)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    private static IReadOnlyList<string> GetAnalysisWarnings(
        DocumentAnalysisResponse analysis,
        bool isStale)
    {
        if (isStale)
        {
            return
            [
                "This document analysis may be out of date because relevant application information changed after analysis. Review the document findings manually."
            ];
        }

        var warnings = analysis.Warnings
            .Where(warning =>
                !warning.StartsWith("AI-extracted information is not verified", StringComparison.OrdinalIgnoreCase) &&
                !warning.StartsWith("Tehisintellekti abil eraldatud teave ei ole kontrollitud", StringComparison.OrdinalIgnoreCase))
            .ToList();
        warnings.AddRange(analysis.ComparisonResults
            .Where(comparison => comparison.Status is not ("match" or "application_value_missing"))
            .Select(comparison => comparison.Explanation));
        return warnings.Distinct(StringComparer.Ordinal).ToArray();
    }

    private static bool IsAnalysisStale(
        MortgageApplication application,
        DocumentAnalysisResponse analysis) =>
        analysis.ComparisonResults.Any(comparison => comparison.FieldPath switch
        {
            "personalInfo" => !NamesEqual(
                comparison.ApplicationValue,
                JoinName(application.PersonalInfo.FirstName, application.PersonalInfo.LastName)),
            "employmentInfo.monthlyNetIncome" =>
                !string.Equals(
                    comparison.ApplicationValue,
                    application.EmploymentInfo.MonthlyNetIncome?.ToString(CultureInfo.InvariantCulture),
                    StringComparison.Ordinal),
            _ => false
        });

    private static string? JoinName(string? firstName, string? lastName)
    {
        var value = string.Join(' ', new[] { firstName, lastName }
            .Where(part => !string.IsNullOrWhiteSpace(part))
            .Select(part => part!.Trim()));
        return value.Length == 0 ? null : value;
    }

    private static bool NamesEqual(string? left, string? right) =>
        string.Equals(NormalizeName(left), NormalizeName(right), StringComparison.OrdinalIgnoreCase);

    private static string NormalizeName(string? value) =>
        string.Join(' ', (value ?? string.Empty)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
