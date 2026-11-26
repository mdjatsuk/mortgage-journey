using MortgageJourney.Api.Models;
using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class MortgageAmortizationScheduleTests
{
    [Fact]
    public void ScheduleEndsAtZeroAndNeverChangesStoredOffer()
    {
        var calculation = new MortgageCalculationService().Calculate(
            propertyPrice: 250000m,
            downPayment: 40000m,
            annualInterestRatePercent: 4.5m,
            loanPeriodYears: 25);
        var offer = new MortgageOffer
        {
            BankName = "Bank B (Simulated)",
            LoanAmount = calculation.LoanAmount,
            TotalInterestRate = 4.5m,
            InterestMargin = 1m,
            ReferenceRate = 3.5m,
            LoanPeriodYears = 25,
            MonthlyPayment = calculation.MonthlyPayment,
            TotalRepayment = calculation.TotalRepayment,
            TotalInterestCost = calculation.TotalInterestCost
        };
        var beforeBalance = offer.LoanAmount;
        var schedule = MortgageAmortizationSchedule.Create(offer);

        Assert.Equal(26, schedule.Years.Count);
        Assert.Equal(beforeBalance, schedule.Years[0].RemainingPrincipal);
        Assert.Equal(0m, schedule.Years[^1].RemainingPrincipal);
        Assert.Equal(beforeBalance, offer.LoanAmount);
        Assert.Equal(offer.TotalInterestCost, schedule.EstimatedTotalInterest);
        Assert.Equal(offer.Id, schedule.OfferId);
        Assert.All(schedule.Years, p => Assert.True(p.RemainingPrincipal >= 0m));
        Assert.True(schedule.Years[^1].CumulativeInterest > 0m);
    }

    [Fact]
    public void ZeroInterestProducesNoInterestCost()
    {
        var calculation = new MortgageCalculationService().Calculate(250000m, 40000m, 0m, 20);
        var offer = new MortgageOffer
        {
            BankName = "Bank A (Simulated)",
            LoanAmount = calculation.LoanAmount,
            TotalInterestRate = 0m,
            LoanPeriodYears = 20,
            MonthlyPayment = calculation.MonthlyPayment,
            TotalRepayment = calculation.TotalRepayment,
            TotalInterestCost = calculation.TotalInterestCost
        };
        var schedule = MortgageAmortizationSchedule.Create(offer);
        Assert.Equal(0m, schedule.Years[^1].CumulativeInterest);
        Assert.Equal(0m, schedule.Years[^1].RemainingPrincipal);
    }
}
