using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed class ApplicationSubmissionService(
    ApplicationStore store,
    IValidationService validationService,
    ApplicationDocumentStore? documentStore = null,
    TimeProvider? timeProvider = null) : IApplicationSubmissionService
{
    public SubmissionResult? Submit(Guid applicationId, SubmitApplicationRequest request)
    {
        return store.Execute(applicationId, application =>
        {
            if (application.Status == ApplicationStatus.Submitted)
                return Failure(
                    "INVALID_SUBMISSION_STATE",
                    "This application has already been submitted.");

            if (!request.Confirmed)
            {
                return Failure(
                    "SUBMISSION_CONFIRMATION_REQUIRED",
                    "Set confirmed to true to explicitly authorize simulated submission.");
            }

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

            var selectedOffer = application.Offers.SingleOrDefault(offer =>
                offer.Id == application.SelectedOfferId && offer.IsEligible);
            if (application.Status != ApplicationStatus.OffersGenerated ||
                selectedOffer is null)
            {
                return Failure(
                    "OFFER_SELECTION_REQUIRED",
                    "Select an eligible offer from the current offer set before submitting.");
            }

            var documentWarnings = ApplicationReviewService.GetDocumentWarnings(
                application,
                documentStore?.ListForReview(applicationId) ?? []);
            if (documentWarnings.Count > 0 && !request.AcknowledgeDocumentWarnings)
            {
                return Failure(
                    "DOCUMENT_WARNINGS_ACKNOWLEDGEMENT_REQUIRED",
                    "Acknowledge the document warnings before submitting.");
            }

            var submittedAt = (timeProvider ?? TimeProvider.System).GetUtcNow();
            application.Status = ApplicationStatus.Submitted;
            application.SubmittedAt = submittedAt;
            return new SubmissionResult(
                new ApplicationSubmissionConfirmation(
                    application.Id,
                    application.Status,
                    submittedAt,
                    "Application submitted successfully. This is a simulated submission.")
                {
                    SelectedOffer = MortgageOfferResponse.From(selectedOffer)
                },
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
