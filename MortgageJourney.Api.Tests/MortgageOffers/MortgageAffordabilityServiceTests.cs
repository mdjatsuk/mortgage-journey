using MortgageJourney.Api.Models;
using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class MortgageAffordabilityServiceTests
{
    private readonly MortgageCalculationService _calculationService = new();
    private readonly MortgageAffordabilityService _service;

    public MortgageAffordabilityServiceTests()
    {
        _service = new MortgageAffordabilityService(
            _calculationService,
            new ScenarioValidationService());
    }

    [Fact]
    public void Assess_LtvBelow85PercentPasses()
    {
        var result = Assess(CreateScenario(downPayment: 40000m), CreateOffer());

        Assert.Equal(80m, result.EstimatedLtvPercentage);
        Assert.True(result.IsLtvWithinLimit);
    }

    [Fact]
    public void Assess_LtvExactly85PercentPasses()
    {
        var result = Assess(CreateScenario(downPayment: 30000m), CreateOffer(downPayment: 30000m));

        Assert.Equal(85m, result.EstimatedLtvPercentage);
        Assert.True(result.IsLtvWithinLimit);
    }

    [Fact]
    public void Assess_LtvAbove85PercentFails()
    {
        var result = Assess(
            CreateScenario(downPayment: 29999.99m),
            CreateOffer(downPayment: 29999.99m));

        Assert.Equal(85.000005m, result.EstimatedLtvPercentage);
        Assert.False(result.IsLtvWithinLimit);
        Assert.Contains(result.Reasons, reason => reason.Contains("LTV exceeds"));
    }

    [Fact]
    public void Assess_DstiBelow50PercentPasses()
    {
        var scenario = CreateScenario(monthlyNetIncome: 3000m);

        var result = Assess(scenario, CreateOffer());

        Assert.True(result.DstiPercentage < 50m);
        Assert.True(result.IsDstiWithinLimit);
    }

    [Fact]
    public void Assess_DstiExactly50PercentPasses()
    {
        var baseScenario = CreateScenario();
        var offer = CreateOffer();
        var payment = StressPayment(baseScenario, offer);
        var scenario = CreateScenario(monthlyNetIncome: payment * 2m);

        var result = Assess(scenario, offer);

        Assert.Equal(50m, result.DstiPercentage);
        Assert.True(result.IsDstiWithinLimit);
        Assert.True(result.IsWithinThresholds);
    }

    [Fact]
    public void Assess_DstiAbove50PercentFails()
    {
        var baseScenario = CreateScenario();
        var offer = CreateOffer();
        var payment = StressPayment(baseScenario, offer);
        var scenario = CreateScenario(monthlyNetIncome: payment * 2m - 1m);

        var result = Assess(scenario, offer);

        Assert.True(result.DstiPercentage > 50m);
        Assert.False(result.IsDstiWithinLimit);
        Assert.Contains(result.Reasons, reason => reason.Contains("DSTI limit"));
    }

    [Fact]
    public void Assess_ExistingMonthlyLoanObligationsReduceDstiCapacity()
    {
        var scenario = CreateScenario(
            monthlyNetIncome: 3000m,
            existingLoanPayments: 1000m);
        var offer = CreateOffer();

        var result = Assess(scenario, offer);

        Assert.Equal(1000m, result.ExistingMonthlyLoanPayments);
        Assert.Equal(500m, result.MaximumNewMortgageMonthlyPayment);
        Assert.Equal(
            decimal.Round(
                (StressPayment(scenario, offer) + 1000m) / 3000m * 100m,
                6,
                MidpointRounding.AwayFromZero),
            result.DstiPercentage);
    }

    [Fact]
    public void Assess_OptionalOtherRecurringIncomeIsIncludedAndDisclosed()
    {
        var scenarioWithoutOtherIncome = CreateScenario(monthlyNetIncome: 2500m);
        var scenarioWithOtherIncome = CreateScenario(
            monthlyNetIncome: 2500m,
            otherMonthlyIncome: 1000m);
        var offer = CreateOffer();

        var withoutOtherIncome = Assess(scenarioWithoutOtherIncome, offer);
        var withOtherIncome = Assess(scenarioWithOtherIncome, offer);

        Assert.Equal(2500m, withoutOtherIncome.TotalMonthlyNetIncome);
        Assert.Equal(3500m, withOtherIncome.TotalMonthlyNetIncome);
        Assert.True(withOtherIncome.DstiPercentage < withoutOtherIncome.DstiPercentage);
        Assert.Contains("user-reported", withOtherIncome.OtherIncomeAssumption);
        Assert.Contains("not verified", withOtherIncome.OtherIncomeAssumption);
    }

    [Fact]
    public void Assess_NoAvailableDstiCapacityDoesNotMarkScenarioAffordable()
    {
        var scenario = CreateScenario(
            propertyPrice: 200000m,
            downPayment: 0m,
            monthlyNetIncome: 1000m,
            existingLoanPayments: 500m);
        var offer = CreateOffer(
            propertyPrice: 200000m,
            downPayment: 0m);

        var result = Assess(scenario, offer);

        Assert.Equal(0m, result.MaximumNewMortgageMonthlyPayment);
        Assert.False(result.IsDstiWithinLimit);
        Assert.False(result.IsWithinThresholds);
    }

    [Fact]
    public void Assess_ContractualVariableRateBelowSixUsesSixPercentStressRate()
    {
        var scenario = CreateScenario();
        var offer = CreateOffer(contractualRate: 4.5m);

        var result = Assess(scenario, offer);
        var expected = _calculationService.Calculate(
            scenario.PropertyPrice!.Value,
            scenario.DownPayment!.Value,
            6m,
            offer.LoanPeriodYears);

        Assert.Equal(6m, result.StressTestAnnualInterestRatePercentage);
        Assert.Equal(expected.MonthlyPayment, result.StressTestMonthlyMortgagePayment);
    }

    [Fact]
    public void Assess_ContractualVariableRateAboveSixUsesContractualRate()
    {
        var scenario = CreateScenario();
        var offer = CreateOffer(contractualRate: 7.25m);

        var result = Assess(scenario, offer);
        var expected = _calculationService.Calculate(
            scenario.PropertyPrice!.Value,
            scenario.DownPayment!.Value,
            7.25m,
            offer.LoanPeriodYears);

        Assert.Equal(7.25m, result.StressTestAnnualInterestRatePercentage);
        Assert.Equal(expected.MonthlyPayment, result.StressTestMonthlyMortgagePayment);
    }

    [Fact]
    public void Assess_LoanTermAt30YearsPasses()
    {
        var scenario = CreateScenario(loanPeriodYears: 30);
        var offer = CreateOffer(loanPeriodYears: 30);

        var result = Assess(scenario, offer);

        Assert.True(result.IsLoanTermWithinLimit);
        Assert.True(result.IsAssessmentComplete);
    }

    [Fact]
    public void Assess_LoanTermAbove30YearsIsNotAffordable()
    {
        var scenario = CreateScenario(loanPeriodYears: 30);
        var offer = CreateOffer(loanPeriodYears: 31);

        var result = Assess(scenario, offer);

        Assert.False(result.IsLoanTermWithinLimit);
        Assert.False(result.IsAssessmentComplete);
        Assert.False(result.IsWithinThresholds);
    }

    [Fact]
    public void Assess_InvalidScenarioDoesNotReturnAffordableResult()
    {
        var scenario = CreateScenario(propertyPrice: 0m, downPayment: 0m);
        var offer = CreateOffer();

        var result = Assess(scenario, offer);

        Assert.False(result.IsAssessmentComplete);
        Assert.Null(result.IsWithinThresholds);
        Assert.False(result.IsLtvWithinLimit.HasValue);
        Assert.Contains(result.Reasons, reason => reason.Contains("Property price"));
    }

    [Fact]
    public void Assess_InconsistentOfferDoesNotReturnAffordableResult()
    {
        var scenario = CreateScenario();
        var offer = CreateOffer(reportedLoanAmount: 1m);

        var result = Assess(scenario, offer);

        Assert.False(result.IsAssessmentComplete);
        Assert.Null(result.IsWithinThresholds);
        Assert.Contains(result.Reasons, reason => reason.Contains("does not match"));
    }

    [Fact]
    public void Assess_DeclaresRateAndRepaymentAssumptions()
    {
        var result = Assess(CreateScenario(), CreateOffer());

        Assert.Contains("variable-rate", result.RateTypeAssumption);
        Assert.Contains("annuity", result.RepaymentTypeAssumption);
        Assert.Contains("Entered property price", result.CollateralValueAssumption);
        Assert.Contains("not a bank decision", result.AssessmentDisclaimer, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Assess_UnsupportedRateThatOverflowsCalculationDoesNotReturnAffordableResult()
    {
        var scenario = CreateScenario();
        var offer = CreateOffer(contractualRate: decimal.MaxValue);

        var result = Assess(scenario, offer);

        Assert.False(result.IsAssessmentComplete);
        Assert.Null(result.IsWithinThresholds);
        Assert.Contains(result.Reasons, reason => reason.Contains("could not be calculated"));
    }

    private MortgageAffordabilityResult Assess(
        MortgageScenario scenario,
        MortgageOffer offer) =>
        _service.Assess(scenario, offer);

    private decimal StressPayment(MortgageScenario scenario, MortgageOffer offer) =>
        _calculationService.Calculate(
            scenario.PropertyPrice!.Value,
            scenario.DownPayment!.Value,
            Math.Max(offer.TotalInterestRate, 6m),
            offer.LoanPeriodYears).MonthlyPayment;

    private static MortgageScenario CreateScenario(
        decimal propertyPrice = 200000m,
        decimal downPayment = 40000m,
        int loanPeriodYears = 25,
        decimal monthlyNetIncome = 4000m,
        decimal existingLoanPayments = 0m,
        decimal? otherMonthlyIncome = null) =>
        new()
        {
            PropertyPrice = propertyPrice,
            DownPayment = downPayment,
            LoanPeriodYears = loanPeriodYears,
            MonthlyNetIncome = monthlyNetIncome,
            ExistingLoanPayments = existingLoanPayments,
            OtherMonthlyIncome = otherMonthlyIncome
        };

    private MortgageOffer CreateOffer(
        decimal propertyPrice = 200000m,
        decimal downPayment = 40000m,
        int loanPeriodYears = 25,
        decimal contractualRate = 4.5m,
        decimal? reportedLoanAmount = null)
    {
        var calculation = _calculationService.Calculate(
            propertyPrice,
            downPayment,
            Math.Min(contractualRate, 10m),
            loanPeriodYears);
        return new MortgageOffer
        {
            BankName = "Mock variable-rate bank",
            PropertyPrice = propertyPrice,
            DownPayment = downPayment,
            LoanAmount = reportedLoanAmount ?? calculation.LoanAmount,
            InterestMargin = 1m,
            ReferenceRate = contractualRate - 1m,
            TotalInterestRate = contractualRate,
            LoanPeriodYears = loanPeriodYears,
            MonthlyPayment = calculation.MonthlyPayment,
            TotalRepayment = calculation.TotalRepayment,
            TotalInterestCost = calculation.TotalInterestCost,
            IsEligible = true
        };
    }
}
