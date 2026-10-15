using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Dtos;

public sealed record MortgageScenarioResponse(
    Guid Id,
    decimal? PropertyPrice,
    decimal? DownPayment,
    int? LoanPeriodYears,
    decimal? MonthlyNetIncome,
    decimal? ExistingLoanPayments,
    decimal? OtherMonthlyIncome,
    IReadOnlyList<MortgageOfferResponse> Offers,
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
            scenario.Offers.Select(MortgageOfferResponse.From).ToArray(),
            scenario.Offers.Count > 0 ? IndicativeOfferDisclosure : null);
}
