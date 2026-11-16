using MortgageJourney.Api.BankAdapters;
using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed record GuestWhatIfRequest
{
    public decimal? PropertyPrice { get; init; }
    public decimal? DownPayment { get; init; }
    public int? LoanPeriodYears { get; init; }
    public decimal? MonthlyNetIncome { get; init; }
    public decimal? ExistingLoanPayments { get; init; }
    public decimal? OtherMonthlyIncome { get; init; }
    public int[]? TermAlternatives { get; init; }
    public decimal? TargetMonthlyPayment { get; init; }
}

public sealed record GuestScenarioOption(int LoanPeriodYears, IReadOnlyList<MortgageScenarioOfferResponse> Offers);
public sealed record GuestScenarioInputs(
    decimal? PropertyPrice, decimal? DownPayment, int? LoanPeriodYears,
    decimal? MonthlyNetIncome, decimal? ExistingLoanPayments, decimal? OtherMonthlyIncome);
public sealed record GuestScenarioSimulationResponse(
    Guid ScenarioId,
    IReadOnlyList<MortgageScenarioOfferResponse> Baseline,
    IReadOnlyList<MortgageScenarioOfferResponse> Simulated,
    bool IsIndicativeSimulation,
    IReadOnlyList<GuestScenarioOption> Alternatives,
    decimal? SuggestedDownPayment = null,
    GuestScenarioInputs? Inputs = null);

public sealed record GuestSimulationResult(GuestScenarioSimulationResponse? Value,
    string? ErrorCode = null, IReadOnlyList<ValidationIssue>? Issues = null);

/// <summary>Read-only scenario simulation, shared by the UI endpoint and conversation agent.</summary>
public sealed class GuestScenarioSimulationEngine(
    IMortgageScenarioService scenarios,
    IScenarioValidationService validator,
    IEnumerable<IBankAdapter> adapters,
    IMortgageAffordabilityService affordability)
{
    private readonly IBankAdapter[] _adapters = adapters.ToArray();

    public GuestSimulationResult Simulate(Guid scenarioId, GuestWhatIfRequest request)
    {
        var original = scenarios.GetScenario(scenarioId);
        if (original is null) return new(null, "SCENARIO_NOT_FOUND");

        var revised = new MortgageScenario
        {
            PropertyPrice = request.PropertyPrice ?? original.PropertyPrice,
            DownPayment = request.DownPayment ?? original.DownPayment,
            LoanPeriodYears = request.LoanPeriodYears ?? original.LoanPeriodYears,
            MonthlyNetIncome = request.MonthlyNetIncome ?? original.MonthlyNetIncome,
            OtherMonthlyIncome = request.OtherMonthlyIncome ?? original.OtherMonthlyIncome,
            ExistingLoanPayments = request.ExistingLoanPayments ?? original.ExistingLoanPayments
        };
        var valid = Validate(revised);
        if (!valid.IsValid) return new(null, "INVALID_SIMULATION", valid.Issues);
        var alternatives = request.TermAlternatives?.Distinct().ToArray() ?? [];
        if (alternatives.Length > 3 || alternatives.Any(term => term is < 1 or > 30))
            return new(null, "INVALID_SIMULATION");

        var baseline = Offers(original);
        var simulated = Offers(revised);
        var comparisons = alternatives.Select(term =>
        {
            var option = Copy(revised);
            option.LoanPeriodYears = term;
            return new GuestScenarioOption(term, Offers(option));
        }).ToArray();

        decimal? suggested = null;
        var simulatedInputs = revised;
        if (request.TargetMonthlyPayment is decimal target)
        {
            if (target is <= 0 or > 100000) return new(null, "INVALID_TARGET");
            var floor = revised.DownPayment!.Value;
            var upper = revised.PropertyPrice!.Value - 1m;
            // Search a non-decreasing down payment, never silently choose a bank or mutate a scenario.
            for (var step = 0; step < 19; step++)
            {
                var middle = decimal.Round((floor + upper) / 2m, 0);
                var test = Copy(revised);
                test.DownPayment = middle;
                var offers = Offers(test).Where(o =>
                    o.IsEligible && o.Affordability.IsWithinThresholds == true).ToArray();
                if (offers.Any(o => o.MonthlyPayment <= target)) upper = middle;
                else floor = middle + 1m;
                if (floor >= upper) break;
            }
            var candidate = Copy(revised);
            candidate.DownPayment = upper;
            if (Offers(candidate).Any(o => o.IsEligible &&
                o.Affordability.IsWithinThresholds == true && o.MonthlyPayment <= target))
            {
                suggested = upper;
                simulated = Offers(candidate);
                simulatedInputs = candidate;
            }
        }
        return new(new GuestScenarioSimulationResponse(
            scenarioId, baseline, simulated, true, comparisons, suggested,
            new GuestScenarioInputs(simulatedInputs.PropertyPrice,simulatedInputs.DownPayment,
                simulatedInputs.LoanPeriodYears,simulatedInputs.MonthlyNetIncome,
                simulatedInputs.ExistingLoanPayments,simulatedInputs.OtherMonthlyIncome)));
    }

    private ValidationResult Validate(MortgageScenario s) => validator.Validate(new MortgageScenarioRequest
    {
        PropertyPrice = s.PropertyPrice,
        DownPayment = s.DownPayment,
        LoanPeriodYears = s.LoanPeriodYears,
        MonthlyNetIncome = s.MonthlyNetIncome,
        ExistingLoanPayments = s.ExistingLoanPayments,
        OtherMonthlyIncome = s.OtherMonthlyIncome
    });

    private IReadOnlyList<MortgageScenarioOfferResponse> Offers(MortgageScenario scenario) =>
        _adapters.Select(adapter => adapter.GenerateOffer(scenario))
            .Select(offer => MortgageScenarioOfferResponse.From(offer, affordability.Assess(scenario, offer)))
            .ToArray();

    private static MortgageScenario Copy(MortgageScenario s) => new()
    {
        PropertyPrice = s.PropertyPrice, DownPayment = s.DownPayment,
        LoanPeriodYears = s.LoanPeriodYears, MonthlyNetIncome = s.MonthlyNetIncome,
        OtherMonthlyIncome = s.OtherMonthlyIncome, ExistingLoanPayments = s.ExistingLoanPayments
    };
}
