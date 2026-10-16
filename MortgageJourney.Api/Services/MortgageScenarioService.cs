using MortgageJourney.Api.BankAdapters;
using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed class MortgageScenarioService(
    MortgageScenarioStore store,
    IScenarioValidationService validationService,
    IEnumerable<IBankAdapter> bankAdapters,
    IMortgageAffordabilityService affordabilityService) : IMortgageScenarioService
{
    public MortgageScenarioResult CreateScenario(MortgageScenarioRequest request)
    {
        var validation = validationService.Validate(request);
        if (!validation.IsValid)
            return InvalidScenario(validation);

        var scenario = store.Create(ToScenario(request));
        return new MortgageScenarioResult(scenario, validation);
    }

    public MortgageScenario? GetScenario(Guid scenarioId) =>
        store.Get(scenarioId);

    public MortgageScenarioDetails? GetScenarioDetails(Guid scenarioId)
    {
        var scenario = store.Get(scenarioId);
        return scenario is null
            ? null
            : new MortgageScenarioDetails(scenario, AssessOffers(scenario));
    }

    public MortgageScenarioResult? UpdateScenario(
        Guid scenarioId,
        MortgageScenarioRequest request)
    {
        var validation = validationService.Validate(request);
        if (!validation.IsValid)
        {
            return store.Get(scenarioId) is null
                ? null
                : InvalidScenario(validation);
        }

        var updated = store.Update(scenarioId, ToScenario(request));
        return updated is null
            ? null
            : new MortgageScenarioResult(updated, validation);
    }

    public OfferGenerationResult? GenerateOffers(Guid scenarioId)
    {
        return store.Execute(scenarioId, scenario =>
        {
            var validation = validationService.Validate(ToRequest(scenario));
            if (!validation.IsValid)
            {
                return new OfferGenerationResult(
                    [],
                    validation,
                    "VALIDATION_FAILED",
                    "Scenario data failed validation.");
            }

            var offers = bankAdapters
                .Select(adapter => adapter.GenerateOffer(scenario))
                .Select(SnapshotOffer)
                .ToArray();

            scenario.Offers = offers.ToList();
            return new OfferGenerationResult(
                offers.Select(SnapshotOffer).ToArray(),
                validation)
            {
                AssessedOffers = AssessOffers(scenario)
            };
        });
    }

    private IReadOnlyList<MortgageScenarioOfferAssessment> AssessOffers(
        MortgageScenario scenario) =>
        scenario.Offers
            .Select(offer => new MortgageScenarioOfferAssessment(
                offer,
                affordabilityService.Assess(scenario, offer)))
            .ToArray();

    private static MortgageScenarioResult InvalidScenario(ValidationResult validation)
    {
        var incomplete = validation.Issues.Any(issue =>
            issue.Code.StartsWith("MISSING_", StringComparison.Ordinal));
        return new MortgageScenarioResult(
            null,
            validation,
            incomplete ? "SCENARIO_INCOMPLETE" : "VALIDATION_FAILED",
            incomplete
                ? "Complete all required scenario fields."
                : "Scenario data failed validation.");
    }

    private static MortgageScenario ToScenario(MortgageScenarioRequest request) =>
        new()
        {
            PropertyPrice = request.PropertyPrice,
            DownPayment = request.DownPayment,
            LoanPeriodYears = request.LoanPeriodYears,
            MonthlyNetIncome = request.MonthlyNetIncome,
            ExistingLoanPayments = request.ExistingLoanPayments,
            OtherMonthlyIncome = request.OtherMonthlyIncome
        };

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

    private static MortgageOffer SnapshotOffer(MortgageOffer offer) =>
        new()
        {
            Id = offer.Id,
            BankName = offer.BankName,
            PropertyPrice = offer.PropertyPrice,
            DownPayment = offer.DownPayment,
            LoanAmount = offer.LoanAmount,
            InterestMargin = offer.InterestMargin,
            ReferenceRate = offer.ReferenceRate,
            TotalInterestRate = offer.TotalInterestRate,
            LoanPeriodYears = offer.LoanPeriodYears,
            MonthlyPayment = offer.MonthlyPayment,
            TotalRepayment = offer.TotalRepayment,
            TotalInterestCost = offer.TotalInterestCost,
            IsEligible = offer.IsEligible,
            Conditions = Array.AsReadOnly(offer.Conditions.ToArray())
        };
}
