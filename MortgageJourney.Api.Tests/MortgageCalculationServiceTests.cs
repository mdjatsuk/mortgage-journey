using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class MortgageCalculationServiceTests
{
    private readonly MortgageCalculationService _service = new();

    [Fact]
    public void Calculate_UsesAnnuityFormulaForMonthlyPayment()
    {
        var result = _service.Calculate(112000m, 12000m, 12m, 1);

        Assert.Equal(100000m, result.LoanAmount);
        Assert.Equal(8884.88m, result.MonthlyPayment);
        Assert.Equal(106618.55m, result.TotalRepayment);
        Assert.Equal(6618.55m, result.TotalInterestCost);
    }

    [Fact]
    public void Calculate_ZeroInterestHasNoInterestCost()
    {
        var result = _service.Calculate(12000m, 0m, 0m, 1);

        Assert.Equal(1000m, result.MonthlyPayment);
        Assert.Equal(12000m, result.TotalRepayment);
        Assert.Equal(0m, result.TotalInterestCost);
    }

    [Fact]
    public void Calculate_ZeroInterestReconcilesFinalInstallmentToPrincipal()
    {
        var result = _service.Calculate(10000.01m, 0m, 0m, 1);

        Assert.Equal(833.33m, result.MonthlyPayment);
        Assert.Equal(10000.01m, result.TotalRepayment);
        Assert.Equal(0m, result.TotalInterestCost);
    }

    [Fact]
    public void Calculate_LowPositiveRateDoesNotReportNegativeInterest()
    {
        var result = _service.Calculate(10000.01m, 0m, 0.001m, 1);

        Assert.True(result.TotalRepayment >= result.LoanAmount);
        Assert.True(result.TotalInterestCost >= 0m);
    }

    [Fact]
    public void Calculate_LongPeriodReducesPaymentAndIncreasesTotalInterest()
    {
        var tenYears = _service.Calculate(200000m, 0m, 5m, 10);
        var twentyYears = _service.Calculate(200000m, 0m, 5m, 20);

        Assert.True(twentyYears.MonthlyPayment < tenYears.MonthlyPayment);
        Assert.True(twentyYears.TotalInterestCost > tenYears.TotalInterestCost);
    }
}
