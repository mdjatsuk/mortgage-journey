namespace MortgageJourney.Api.Services;

public interface IMortgageCalculationService
{
    MortgageCalculation Calculate(
        decimal propertyPrice,
        decimal downPayment,
        decimal annualInterestRatePercent,
        int loanPeriodYears);
}
