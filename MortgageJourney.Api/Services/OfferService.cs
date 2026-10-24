using MortgageJourney.Api.BankAdapters;
using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed class OfferService(
    ApplicationStore store,
    IValidationService validationService,
    IEnumerable<IBankAdapter> bankAdapters) : IOfferService
{
    public OfferGenerationResult? GenerateOffers(Guid applicationId)
    {
        return store.Execute(applicationId, application =>
        {
            if (application.Status == ApplicationStatus.Submitted)
            {
                return new OfferGenerationResult(
                    [],
                    new ValidationResult(true, []),
                    "INVALID_SUBMISSION_STATE",
                    "Offers cannot be regenerated after submission.");
            }

            var validation = validationService.Validate(application);
            if (!validation.IsValid)
            {
                var incomplete = validation.Issues.Any(issue =>
                    issue.Code.StartsWith("MISSING_", StringComparison.Ordinal));
                return new OfferGenerationResult(
                    [],
                    validation,
                    incomplete ? "APPLICATION_INCOMPLETE" : "VALIDATION_FAILED",
                    incomplete
                        ? "Complete all required application fields before generating offers."
                        : "Application data failed validation.");
            }

            var offers = bankAdapters
                .Select(adapter => ApplicationStore.Snapshot(adapter.GenerateOffer(
                    application,
                    application.LoanPeriodYears)))
                .ToArray();

            application.Offers = offers.ToList();
            application.Recommendation = null;
            application.SelectedOfferId = null;
            application.Status = ApplicationStatus.OffersGenerated;

            return new OfferGenerationResult(offers, validation);
        });
    }

    public IReadOnlyList<MortgageOffer>? GetOffers(Guid applicationId)
    {
        return store.Execute(
            applicationId,
            application => application.Offers.Select(ApplicationStore.Snapshot).ToArray());
    }
}
