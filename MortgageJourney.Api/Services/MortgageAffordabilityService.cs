using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed class MortgageAffordabilityService(
    IMortgageCalculationService calculationService,
    IScenarioValidationService scenarioValidationService)
    : IMortgageAffordabilityService
{
    private const decimal LtvLimitPercentage = 85m;
    private const decimal DstiLimitPercentage = 50m;
    private const decimal MinimumStressRatePercentage = 6m;
    private const int MaximumLoanTermYears = 30;
    private const decimal MaximumMonthlyAmount = 100000m;
    private const decimal MaximumPropertyAmount = 10000000m;
    private const int PercentageDecimalPlaces = 6;

    private const string CollateralValueAssumption =
        "Entered property price is used as estimated collateral value because an independent valuation is unavailable.";
    private const string RateTypeAssumption =
        "Current mock offers are treated as variable-rate mortgages for stress testing.";
    private const string RepaymentTypeAssumption =
        "The existing level-payment annuity calculation is used; other repayment schedules are unsupported.";
    private const string OtherIncomeAssumption =
        "Other monthly income is user-reported recurring net income and is not verified or guaranteed to be accepted by a bank.";
    private const string AssessmentDisclaimer =
        "This result only checks the modeled thresholds and is not a bank decision, loan approval, or guarantee of qualification.";

    public MortgageAffordabilityResult Assess(
        MortgageScenario scenario,
        MortgageOffer offer)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        ArgumentNullException.ThrowIfNull(offer);

        var reasons = new List<string>();
        var scenarioValidation = scenarioValidationService.Validate(ToRequest(scenario));
        reasons.AddRange(scenarioValidation.Issues.Select(issue => issue.Message));

        var loanAmount = TryGetLoanAmount(scenario, reasons);
        var estimatedLtv = TryGetEstimatedLtv(scenario, loanAmount, reasons);
        var totalMonthlyNetIncome = TryGetTotalMonthlyNetIncome(scenario, reasons);
        var existingPayments = TryGetExistingPayments(scenario, reasons);
        var loanTermWithinLimit = TryGetLoanTermCheck(scenario, offer, reasons);
        var stressRate = TryGetStressRate(offer, reasons);
        var offerMatchesScenario = ValidateOfferMatchesScenario(scenario, offer, loanAmount, reasons);

        decimal? stressPayment = null;
        if (loanAmount is not null &&
            loanTermWithinLimit == true &&
            stressRate is not null &&
            offerMatchesScenario)
        {
            try
            {
                stressPayment = calculationService.Calculate(
                    scenario.PropertyPrice!.Value,
                    scenario.DownPayment!.Value,
                    stressRate.Value,
                    offer.LoanPeriodYears).MonthlyPayment;
            }
            catch (OverflowException)
            {
                reasons.Add("Stress-test mortgage payment could not be calculated for these inputs.");
            }
        }

        decimal? maximumNewMortgagePayment = totalMonthlyNetIncome is not null &&
                                             existingPayments is not null
            ? RoundMoney(Math.Max(
                0m,
                totalMonthlyNetIncome.Value * DstiLimitPercentage / 100m -
                existingPayments.Value))
            : null;

        decimal? dsti = null;
        bool? dstiWithinLimit = null;
        if (stressPayment is not null &&
            totalMonthlyNetIncome is > 0m &&
            existingPayments is not null)
        {
            var monthlyDebtService = stressPayment.Value + existingPayments.Value;
            var unroundedDsti = monthlyDebtService / totalMonthlyNetIncome.Value * 100m;
            dsti = RoundPercentage(unroundedDsti);
            dstiWithinLimit = unroundedDsti <= DstiLimitPercentage;
            if (dstiWithinLimit == false)
            {
                reasons.Add(
                    $"Stress-test debt service exceeds the {DstiLimitPercentage}% DSTI limit.");
            }
        }

        bool? ltvWithinLimit = null;
        if (estimatedLtv is not null)
        {
            var unroundedLtv = loanAmount!.Value / scenario.PropertyPrice!.Value * 100m;
            ltvWithinLimit = unroundedLtv <= LtvLimitPercentage;
            if (ltvWithinLimit == false)
                reasons.Add($"Estimated LTV exceeds the {LtvLimitPercentage}% limit.");
        }

        if (loanTermWithinLimit == false)
            reasons.Add($"Loan term exceeds the {MaximumLoanTermYears}-year standard limit.");

        var isAssessmentComplete =
            scenarioValidation.IsValid &&
            loanAmount is not null &&
            estimatedLtv is not null &&
            totalMonthlyNetIncome is not null &&
            existingPayments is not null &&
            stressRate is not null &&
            stressPayment is not null &&
            dstiWithinLimit is not null &&
            ltvWithinLimit is not null &&
            loanTermWithinLimit is not null &&
            offerMatchesScenario;
        bool? withinThresholds =
            ltvWithinLimit == false ||
            dstiWithinLimit == false ||
            loanTermWithinLimit == false
                ? false
                : isAssessmentComplete
                    ? true
                    : null;

        return new MortgageAffordabilityResult(
            isAssessmentComplete,
            withinThresholds,
            loanAmount,
            estimatedLtv,
            LtvLimitPercentage,
            ltvWithinLimit,
            totalMonthlyNetIncome,
            existingPayments,
            stressRate,
            stressPayment,
            dsti,
            DstiLimitPercentage,
            dstiWithinLimit,
            maximumNewMortgagePayment,
            loanTermWithinLimit,
            Array.AsReadOnly(reasons.Distinct(StringComparer.Ordinal).ToArray()),
            CollateralValueAssumption,
            RateTypeAssumption,
            RepaymentTypeAssumption,
            OtherIncomeAssumption,
            AssessmentDisclaimer);
    }

    private static decimal? TryGetLoanAmount(
        MortgageScenario scenario,
        ICollection<string> reasons)
    {
        if (scenario.PropertyPrice is not > 0m ||
            scenario.PropertyPrice > MaximumPropertyAmount ||
            scenario.DownPayment is null ||
            scenario.DownPayment < 0m ||
            scenario.DownPayment >= scenario.PropertyPrice)
        {
            if (scenario.PropertyPrice is null || scenario.DownPayment is null)
                reasons.Add("Property price and down payment are required to calculate loan amount.");
            return null;
        }

        return scenario.PropertyPrice.Value - scenario.DownPayment.Value;
    }

    private static decimal? TryGetEstimatedLtv(
        MortgageScenario scenario,
        decimal? loanAmount,
        ICollection<string> reasons)
    {
        if (loanAmount is null || scenario.PropertyPrice is not > 0m)
        {
            reasons.Add("Estimated LTV cannot be calculated without a positive property value.");
            return null;
        }

        return RoundPercentage(loanAmount.Value / scenario.PropertyPrice.Value * 100m);
    }

    private static decimal? TryGetTotalMonthlyNetIncome(
        MortgageScenario scenario,
        ICollection<string> reasons)
    {
        if (scenario.MonthlyNetIncome is not > 0m ||
            scenario.MonthlyNetIncome > MaximumMonthlyAmount ||
            scenario.OtherMonthlyIncome is < 0m or > MaximumMonthlyAmount)
        {
            if (scenario.MonthlyNetIncome is null)
                reasons.Add("Monthly net income is required to calculate DSTI.");
            return null;
        }

        return scenario.MonthlyNetIncome.Value + (scenario.OtherMonthlyIncome ?? 0m);
    }

    private static decimal? TryGetExistingPayments(
        MortgageScenario scenario,
        ICollection<string> reasons)
    {
        if (scenario.ExistingLoanPayments is null ||
            scenario.ExistingLoanPayments < 0m ||
            scenario.ExistingLoanPayments > MaximumMonthlyAmount)
        {
            if (scenario.ExistingLoanPayments is null)
                reasons.Add("Existing monthly loan payments are required to calculate DSTI.");
            return null;
        }

        return scenario.ExistingLoanPayments.Value;
    }

    private static bool? TryGetLoanTermCheck(
        MortgageScenario scenario,
        MortgageOffer offer,
        ICollection<string> reasons)
    {
        if (scenario.LoanPeriodYears is null)
        {
            reasons.Add("A desired loan term is required.");
            return null;
        }

        if (scenario.LoanPeriodYears <= 0 || scenario.LoanPeriodYears > MaximumLoanTermYears)
            return false;

        if (offer.LoanPeriodYears <= 0)
        {
            reasons.Add("The offer does not specify a supported positive loan term.");
            return false;
        }

        return offer.LoanPeriodYears <= MaximumLoanTermYears;
    }

    private static decimal? TryGetStressRate(
        MortgageOffer offer,
        ICollection<string> reasons)
    {
        if (offer.TotalInterestRate < 0m)
        {
            reasons.Add("The offer's annual contractual interest rate cannot be negative.");
            return null;
        }

        return Math.Max(offer.TotalInterestRate, MinimumStressRatePercentage);
    }

    private static bool ValidateOfferMatchesScenario(
        MortgageScenario scenario,
        MortgageOffer offer,
        decimal? loanAmount,
        ICollection<string> reasons)
    {
        if (loanAmount is null)
            return false;

        if (offer.PropertyPrice != scenario.PropertyPrice ||
            offer.DownPayment != scenario.DownPayment ||
            offer.LoanAmount != loanAmount)
        {
            reasons.Add("The mortgage offer does not match the supplied scenario inputs.");
            return false;
        }

        return true;
    }

    private static MortgageScenarioRequest ToRequest(MortgageScenario scenario) =>
        new()
        {
            PropertyPrice = scenario.PropertyPrice,
            DownPayment = scenario.DownPayment,
            LoanPeriodYears = scenario.LoanPeriodYears,
            MonthlyNetIncome = scenario.MonthlyNetIncome,
            ExistingLoanPayments = scenario.ExistingLoanPayments,
            OtherMonthlyIncome = scenario.OtherMonthlyIncome
        };

    private static decimal RoundPercentage(decimal value) =>
        decimal.Round(value, PercentageDecimalPlaces, MidpointRounding.AwayFromZero);

    private static decimal RoundMoney(decimal value) =>
        decimal.Round(value, 2, MidpointRounding.AwayFromZero);
}
