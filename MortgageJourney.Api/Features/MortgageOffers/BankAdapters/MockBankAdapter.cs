using MortgageJourney.Api.Models;
using MortgageJourney.Api.Services;

namespace MortgageJourney.Api.BankAdapters;

public abstract class MockBankAdapter(
    IMortgageCalculationService calculationService,
    MockOfferSettings settings) : IBankAdapter
{
    protected abstract decimal InterestMargin { get; }

    protected abstract int MaximumLoanPeriodYears { get; }

    protected abstract decimal MinimumDownPaymentRatio { get; }

    public abstract string BankName { get; }

    public MortgageOffer GenerateOffer(
        MortgageApplication application,
        int? loanPeriodYearsOverride = null)
    {
        var propertyPrice = application.PropertyInfo.PropertyPrice
            ?? throw new InvalidOperationException("A property price is required to generate an offer.");
        var downPayment = application.PropertyInfo.DownPayment
            ?? throw new InvalidOperationException("A down payment is required to generate an offer.");
        var selectedPeriodYears = loanPeriodYearsOverride ?? MaximumLoanPeriodYears;
        return GenerateOffer(propertyPrice, downPayment, selectedPeriodYears);
    }

    public MortgageOffer GenerateOffer(MortgageScenario scenario)
    {
        var propertyPrice = scenario.PropertyPrice
            ?? throw new InvalidOperationException("A property price is required to generate an offer.");
        var downPayment = scenario.DownPayment
            ?? throw new InvalidOperationException("A down payment is required to generate an offer.");
        var loanPeriodYears = scenario.LoanPeriodYears
            ?? throw new InvalidOperationException("A loan period is required to generate an offer.");

        return GenerateOffer(propertyPrice, downPayment, loanPeriodYears);
    }

    private MortgageOffer GenerateOffer(
        decimal propertyPrice,
        decimal downPayment,
        int selectedPeriodYears)
    {
        var totalInterestRate = settings.ReferenceRate + InterestMargin;
        var exceedsMaximumPeriod = selectedPeriodYears > MaximumLoanPeriodYears;
        var calculationPeriodYears = Math.Min(selectedPeriodYears, MaximumLoanPeriodYears);
        var calculation = calculationService.Calculate(
            propertyPrice,
            downPayment,
            totalInterestRate,
            calculationPeriodYears);
        var conditions = new List<string>();
        var actualDownPaymentRatio = downPayment / propertyPrice;

        if (actualDownPaymentRatio < MinimumDownPaymentRatio)
        {
            conditions.Add(
                $"Minimum down payment is {MinimumDownPaymentRatio:P0} of the property price.");
        }

        if (exceedsMaximumPeriod)
        {
            conditions.Add(
                $"Requested loan period exceeds this bank's maximum of {MaximumLoanPeriodYears} years.");
        }

        return new MortgageOffer
        {
            BankName = BankName,
            PropertyPrice = propertyPrice,
            DownPayment = downPayment,
            LoanAmount = calculation.LoanAmount,
            InterestMargin = InterestMargin,
            ReferenceRate = settings.ReferenceRate,
            TotalInterestRate = totalInterestRate,
            LoanPeriodYears = calculationPeriodYears,
            MonthlyPayment = calculation.MonthlyPayment,
            TotalRepayment = calculation.TotalRepayment,
            TotalInterestCost = calculation.TotalInterestCost,
            IsEligible = conditions.Count == 0,
            Conditions = conditions
        };
    }
}
