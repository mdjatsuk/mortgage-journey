using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed class ApplicationSummaryService(
    ApplicationStore store,
    IApplicationProgressService progressService)
    : IApplicationSummaryService
{
    public ApplicationSummaryResponse? GetSummary(Guid applicationId)
    {
        return store.Execute(applicationId, application =>
        {
            var personal = application.PersonalInfo;
            var employment = application.EmploymentInfo;
            var financial = application.FinancialInfo;
            var property = application.PropertyInfo;
            var loanAmount = property.PropertyPrice is not null && property.DownPayment is not null
                ? property.PropertyPrice - property.DownPayment
                : null;

            return new ApplicationSummaryResponse(
                application.Id,
                progressService.GetCurrentStep(application),
                application.Status,
                new ApplicantSummary(
                    personal.FirstName,
                    personal.LastName,
                    personal.BirthDate,
                    personal.Email,
                    personal.Phone,
                    personal.MaritalStatus,
                    personal.Dependants),
                new EmploymentSummary(
                    employment.EmploymentType,
                    employment.MonthlyNetIncome,
                    employment.OtherMonthlyIncome),
                new FinancialSummary(
                    financial.ExistingLoanPayments,
                    financial.CreditCardLimits),
                new PropertySummary(
                    property.PropertyType,
                    property.Location,
                    property.PropertyPrice,
                    property.DownPayment),
                loanAmount,
                application.Offers.Select(MortgageOfferResponse.From).ToArray(),
                application.Recommendation is null
                    ? null
                    : MortgageRecommendationResponse.From(application.Recommendation))
            {
                SelectedOfferId = application.SelectedOfferId,
                SelectedOffer = application.Offers
                    .Where(offer => offer.Id == application.SelectedOfferId)
                    .Select(MortgageOfferResponse.From)
                    .SingleOrDefault()
            };
        });
    }
}
