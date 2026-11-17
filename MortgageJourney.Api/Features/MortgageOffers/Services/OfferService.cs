using MortgageJourney.Api.BankAdapters;
using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed class OfferService(
    ApplicationStore store,
    IValidationService validationService,
    IEnumerable<IBankAdapter> bankAdapters,
    IMortgageAffordabilityService? affordabilityService = null) : IOfferService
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

            // Use the same DSTI, LTV and stress test for the authenticated application
            // as for indicative guest results. Otherwise a document correction could
            // change the income without affecting the selected offer's eligibility.
            var scenario = new MortgageScenario
            {
                PropertyPrice = application.PropertyInfo.PropertyPrice,
                DownPayment = application.PropertyInfo.DownPayment,
                LoanPeriodYears = application.LoanPeriodYears,
                MonthlyNetIncome = application.EmploymentInfo.MonthlyNetIncome,
                OtherMonthlyIncome = application.EmploymentInfo.OtherMonthlyIncome,
                ExistingLoanPayments = application.FinancialInfo.ExistingLoanPayments
            };
            var offers = bankAdapters
                .Select(adapter => ApplicationStore.Snapshot(adapter.GenerateOffer(
                    application, application.LoanPeriodYears)))
                .ToArray();
            if (affordabilityService is not null)
            {
                foreach (var offer in offers)
                {
                    // A full authenticated application may omit the optional
                    // loan term. The simulated adapter then defaults to its
                    // own term (usually 30 years), which must also be the
                    // term assessed for affordability.
                    scenario.LoanPeriodYears = offer.LoanPeriodYears;
                    var assessment = affordabilityService.Assess(scenario, offer);
                    offer.Affordability = assessment;
                    offer.IsEligible = offer.IsEligible &&
                        assessment.IsAssessmentComplete &&
                        assessment.IsWithinThresholds == true;
                }
            }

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
