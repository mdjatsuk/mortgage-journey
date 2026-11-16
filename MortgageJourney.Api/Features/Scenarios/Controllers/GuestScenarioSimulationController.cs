using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MortgageJourney.Api.BankAdapters;
using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;
using MortgageJourney.Api.Services;

namespace MortgageJourney.Api.Controllers;

// Read-only, anonymous what-if analysis; does not mutate the source scenario,
// issue conversion tokens, or require a personal application.
[ApiController]
[Route("api/scenarios/{scenarioId:guid}/simulate")]
public sealed class GuestScenarioSimulationController(
    IMortgageScenarioService scenarios,
    IScenarioValidationService validation,
    IEnumerable<IBankAdapter> bankAdapters,
    IMortgageAffordabilityService affordability) : ControllerBase
{
    [HttpPost]
    [EnableRateLimiting("copilot")]
    public ActionResult<GuestScenarioSimulationResponse> Simulate(
        Guid scenarioId, ScenarioSimulationRequest request)
    {
        var original = scenarios.GetScenario(scenarioId);
        if (original is null) return NotFound(new { code = "SCENARIO_NOT_FOUND" });
        var revised = new MortgageScenario
        {
            PropertyPrice = request.PropertyPrice ?? original.PropertyPrice,
            DownPayment = request.DownPayment ?? original.DownPayment,
            LoanPeriodYears = request.LoanPeriodYears ?? original.LoanPeriodYears,
            MonthlyNetIncome = original.MonthlyNetIncome,
            OtherMonthlyIncome = original.OtherMonthlyIncome,
            ExistingLoanPayments = original.ExistingLoanPayments
        };
        var result = validation.Validate(new MortgageScenarioRequest
        {
            PropertyPrice = revised.PropertyPrice,
            DownPayment = revised.DownPayment,
            LoanPeriodYears = revised.LoanPeriodYears,
            MonthlyNetIncome = revised.MonthlyNetIncome,
            OtherMonthlyIncome = revised.OtherMonthlyIncome,
            ExistingLoanPayments = revised.ExistingLoanPayments
        });
        if (!result.IsValid) return UnprocessableEntity(new ApiErrorResponse(
            "INVALID_SIMULATION", "The requested scenario is invalid.", result.Issues));

        var baseline = bankAdapters.Select(b => b.GenerateOffer(original))
            .Select(o => MortgageScenarioOfferResponse.From(o, affordability.Assess(original, o))).ToArray();
        var proposed = bankAdapters.Select(b => b.GenerateOffer(revised))
            .Select(o => MortgageScenarioOfferResponse.From(o, affordability.Assess(revised, o))).ToArray();

        return Ok(new GuestScenarioSimulationResponse(
            scenarioId, baseline, proposed, true));
    }
}

public sealed record GuestScenarioSimulationResponse(
    Guid ScenarioId,
    IReadOnlyList<MortgageScenarioOfferResponse> Baseline,
    IReadOnlyList<MortgageScenarioOfferResponse> Simulated,
    bool IsIndicativeSimulation);
