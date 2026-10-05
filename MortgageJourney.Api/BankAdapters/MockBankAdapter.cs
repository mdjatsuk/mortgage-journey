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

    public MortgageOffer GenerateOffer(MortgageApplication application)
    {
        var propertyPrice = application.PropertyInfo.PropertyPrice
            ?? throw new InvalidOperationException("A property price is required to generate an offer.");
        var downPayment = application.PropertyInfo.DownPayment
            ?? throw new InvalidOperationException("A down payment is required to generate an offer.");
        var totalInterestRate = settings.ReferenceRate + InterestMargin;
        var calculation = calculationService.Calculate(
            propertyPrice,
            downPayment,
            totalInterestRate,
            MaximumLoanPeriodYears);
        var conditions = new List<string>();
        var actualDownPaymentRatio = downPayment / propertyPrice;

        if (actualDownPaymentRatio < MinimumDownPaymentRatio)
        {
            conditions.Add(
                $"Minimum down payment is {MinimumDownPaymentRatio:P0} of the property price.");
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
            LoanPeriodYears = MaximumLoanPeriodYears,
            MonthlyPayment = calculation.MonthlyPayment,
            TotalRepayment = calculation.TotalRepayment,
            TotalInterestCost = calculation.TotalInterestCost,
            IsEligible = conditions.Count == 0,
            Conditions = conditions
        };
    }
}
