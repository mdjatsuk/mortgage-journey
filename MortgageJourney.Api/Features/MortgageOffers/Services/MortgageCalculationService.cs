namespace MortgageJourney.Api.Services;

public sealed class MortgageCalculationService : IMortgageCalculationService
{
    public MortgageCalculation Calculate(
        decimal propertyPrice,
        decimal downPayment,
        decimal annualInterestRatePercent,
        int loanPeriodYears)
    {
        if (propertyPrice <= 0)
            throw new ArgumentOutOfRangeException(nameof(propertyPrice), "Property price must be greater than zero.");
        if (downPayment < 0 || downPayment > propertyPrice)
            throw new ArgumentOutOfRangeException(nameof(downPayment), "Down payment must be between zero and the property price.");
        if (annualInterestRatePercent < 0)
            throw new ArgumentOutOfRangeException(nameof(annualInterestRatePercent), "Interest rate cannot be negative.");
        if (loanPeriodYears <= 0)
            throw new ArgumentOutOfRangeException(nameof(loanPeriodYears), "Loan period must be greater than zero.");

        var loanAmount = propertyPrice - downPayment;
        if (loanAmount == 0)
        {
            return new MortgageCalculation(0m, 0m, 0m, 0m);
        }

        var paymentCount = checked(loanPeriodYears * 12);
        var monthlyRate = annualInterestRatePercent / 100m / 12m;
        if (monthlyRate == 0)
        {
            var regularPayment = decimal.Round(
                loanAmount / paymentCount,
                2,
                MidpointRounding.AwayFromZero);
            var zeroRateFinalPayment = decimal.Round(
                loanAmount - regularPayment * (paymentCount - 1),
                2,
                MidpointRounding.AwayFromZero);
            var zeroRateTotalRepayment =
                regularPayment * (paymentCount - 1) + zeroRateFinalPayment;

            return new MortgageCalculation(
                loanAmount,
                regularPayment,
                zeroRateTotalRepayment,
                zeroRateTotalRepayment - loanAmount);
        }

        var growthFactor = 1m;
        for (var month = 0; month < paymentCount; month++)
        {
            growthFactor *= 1m + monthlyRate;
        }

        var monthlyPayment = loanAmount * monthlyRate * growthFactor / (growthFactor - 1m);
        var roundedMonthlyPayment = decimal.Round(monthlyPayment, 2, MidpointRounding.AwayFromZero);
        var remainingBalance = loanAmount;
        for (var month = 0; month < paymentCount - 1; month++)
        {
            remainingBalance = remainingBalance * (1m + monthlyRate) - roundedMonthlyPayment;
        }

        var finalPayment = decimal.Round(
            remainingBalance * (1m + monthlyRate),
            2,
            MidpointRounding.AwayFromZero);
        var totalRepayment = roundedMonthlyPayment * (paymentCount - 1) + finalPayment;

        return new MortgageCalculation(
            loanAmount,
            roundedMonthlyPayment,
            totalRepayment,
            totalRepayment - loanAmount);
    }
}
