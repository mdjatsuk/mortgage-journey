namespace MortgageJourney.Api.Models;

public sealed record MortgageAffordabilityResult(
    bool IsAssessmentComplete,
    bool? IsWithinThresholds,
    decimal? LoanAmount,
    decimal? EstimatedLtvPercentage,
    decimal LtvLimitPercentage,
    bool? IsLtvWithinLimit,
    decimal? TotalMonthlyNetIncome,
    decimal? ExistingMonthlyLoanPayments,
    decimal? StressTestAnnualInterestRatePercentage,
    decimal? StressTestMonthlyMortgagePayment,
    decimal? DstiPercentage,
    decimal DstiLimitPercentage,
    bool? IsDstiWithinLimit,
    decimal? MaximumNewMortgageMonthlyPayment,
    bool? IsLoanTermWithinLimit,
    IReadOnlyList<string> Reasons,
    string CollateralValueAssumption,
    string RateTypeAssumption,
    string RepaymentTypeAssumption,
    string OtherIncomeAssumption,
    string AssessmentDisclaimer);
