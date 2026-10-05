using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed class ApplicationSubmissionService(
    ApplicationStore store,
    IValidationService validationService) : IApplicationSubmissionService
{
    public SubmissionResult? Submit(Guid applicationId)
    {
        return store.Execute(applicationId, application =>
        {
            var validation = validationService.Validate(application);
            if (!validation.IsValid)
            {
                var hasMissingFields = validation.Issues.Any(issue =>
                    issue.Code.StartsWith("MISSING_", StringComparison.Ordinal));
                return Failure(
                    hasMissingFields ? "APPLICATION_INCOMPLETE" : "VALIDATION_FAILED",
                    hasMissingFields
                        ? "Complete all required application fields before submitting."
                        : "Application data failed validation.",
                    validation.Issues);
            }

            if (application.Offers.Count == 0)
            {
                return Failure(
                    "OFFERS_UNAVAILABLE",
                    "Generate offers before submitting the application.");
            }

            if (application.Status != ApplicationStatus.OffersGenerated ||
                application.Recommendation is null ||
                !application.Offers.Any(offer =>
                    offer.Id == application.Recommendation.OfferId && offer.IsEligible))
            {
                return Failure(
                    "INVALID_SUBMISSION_STATE",
                    "A valid recommendation based on the current offers is required before submission.");
            }

            application.Status = ApplicationStatus.Submitted;
            application.CurrentStep = "submitted";

            return new SubmissionResult(
                new ApplicationSubmissionConfirmation(
                    application.Id,
                    application.Status,
                    DateTimeOffset.UtcNow,
                    "Application submitted successfully. This is a simulated submission."),
                null,
                null,
                []);
        });
    }

    private static SubmissionResult Failure(
        string code,
        string message,
        IReadOnlyList<ValidationIssue>? issues = null)
    {
        return new SubmissionResult(null, code, message, issues ?? []);
    }
}
