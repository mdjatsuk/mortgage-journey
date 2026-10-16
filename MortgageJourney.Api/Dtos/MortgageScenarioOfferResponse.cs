using MortgageJourney.Api.Models;
using MortgageJourney.Api.Services;

namespace MortgageJourney.Api.Dtos;

public sealed record MortgageScenarioOfferResponse(
    Guid Id,
    string BankName,
    decimal PropertyPrice,
    decimal DownPayment,
    decimal LoanAmount,
    decimal InterestMargin,
    decimal ReferenceRate,
    decimal TotalInterestRate,
    int LoanPeriodYears,
    decimal MonthlyPayment,
    decimal TotalRepayment,
    decimal TotalInterestCost,
    bool IsEligible,
    IReadOnlyList<string> Conditions,
    MortgageAffordabilityResult Affordability)
{
    public static MortgageScenarioOfferResponse From(
        MortgageOffer offer,
        MortgageAffordabilityResult affordability) =>
        new(
            offer.Id,
            offer.BankName,
            offer.PropertyPrice,
            offer.DownPayment,
            offer.LoanAmount,
            offer.InterestMargin,
            offer.ReferenceRate,
            offer.TotalInterestRate,
            offer.LoanPeriodYears,
            offer.MonthlyPayment,
            offer.TotalRepayment,
            offer.TotalInterestCost,
            offer.IsEligible,
            offer.Conditions.ToArray(),
            affordability);

    public static MortgageScenarioOfferResponse From(
        MortgageScenarioOfferAssessment assessedOffer) =>
        From(assessedOffer.Offer, assessedOffer.Assessment);
}
