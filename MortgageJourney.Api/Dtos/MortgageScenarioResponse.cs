using MortgageJourney.Api.Models;
using MortgageJourney.Api.Services;

namespace MortgageJourney.Api.Dtos;

public sealed record MortgageScenarioResponse(
    Guid Id,
    decimal? PropertyPrice,
    decimal? DownPayment,
    int? LoanPeriodYears,
    decimal? MonthlyNetIncome,
    decimal? ExistingLoanPayments,
    decimal? OtherMonthlyIncome,
    IReadOnlyList<MortgageScenarioOfferResponse> Offers,
    string? OfferDisclosure)
{
    public const string IndicativeOfferDisclosure =
        "These are indicative simulations, not real bank offers or loan approvals.";

    public static MortgageScenarioResponse From(MortgageScenario scenario) =>
        new(
            scenario.Id,
            scenario.PropertyPrice,
            scenario.DownPayment,
            scenario.LoanPeriodYears,
            scenario.MonthlyNetIncome,
            scenario.ExistingLoanPayments,
            scenario.OtherMonthlyIncome,
            [],
            null);

    public static MortgageScenarioResponse From(MortgageScenarioDetails details) =>
        new(
            details.Scenario.Id,
            details.Scenario.PropertyPrice,
            details.Scenario.DownPayment,
            details.Scenario.LoanPeriodYears,
            details.Scenario.MonthlyNetIncome,
            details.Scenario.ExistingLoanPayments,
            details.Scenario.OtherMonthlyIncome,
            details.AssessedOffers.Select(MortgageScenarioOfferResponse.From).ToArray(),
            details.Scenario.Offers.Count > 0 ? IndicativeOfferDisclosure : null);
}
