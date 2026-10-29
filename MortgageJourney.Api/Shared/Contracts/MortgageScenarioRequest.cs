namespace MortgageJourney.Api.Dtos;

public sealed record MortgageScenarioRequest
{
    public decimal? PropertyPrice { get; init; }

    public decimal? DownPayment { get; init; }

    public int? LoanPeriodYears { get; init; }

    public decimal? MonthlyNetIncome { get; init; }

    public decimal? ExistingLoanPayments { get; init; }

    public decimal? OtherMonthlyIncome { get; init; }
}
