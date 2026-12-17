using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MortgageJourney.Api.Services;

namespace MortgageJourney.Api.Controllers;

[ApiController]
[Route("api/scenarios/{scenarioId:guid}/simulate")]
public sealed class GuestScenarioSimulationController(GuestScenarioSimulationEngine engine) : ControllerBase
{
    [HttpPost]
    [EnableRateLimiting("copilot")]
    public ActionResult<GuestScenarioSimulationResponse> Simulate(
        Guid scenarioId, GuestWhatIfRequest request)
    {
        var result = engine.Simulate(scenarioId, request);
        if (result.Value is not null) return Ok(result.Value);
        return result.ErrorCode == "SCENARIO_NOT_FOUND"
            ? NotFound(new { code = result.ErrorCode })
            : UnprocessableEntity(new {
                code = result.ErrorCode ?? "INVALID_SIMULATION",
                message = "The simulated inputs do not meet the scenario rules.",
                issues = result.Issues ?? []
            });
    }
}
