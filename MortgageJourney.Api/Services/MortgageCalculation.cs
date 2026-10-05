namespace MortgageJourney.Api.Services;

public sealed record MortgageCalculation(
    decimal LoanAmount,
    decimal MonthlyPayment,
    decimal TotalRepayment,
    decimal TotalInterestCost);
