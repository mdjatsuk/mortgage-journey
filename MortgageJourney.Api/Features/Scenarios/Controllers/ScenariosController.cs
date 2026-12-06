using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Services;

namespace MortgageJourney.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/scenarios")]
public sealed class ScenariosController(IMortgageScenarioService scenarioService)
    : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<MortgageScenarioResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status422UnprocessableEntity)]
    public ActionResult<MortgageScenarioResponse> CreateScenario(
        MortgageScenarioRequest request)
    {
        var result = scenarioService.CreateScenario(request);
        if (result.Scenario is null)
        {
            return UnprocessableEntity(Error(
                result.ErrorCode ?? "VALIDATION_FAILED",
                result.ErrorMessage ?? "Scenario data failed validation.",
                result.Validation.Issues));
        }

        var response = MortgageScenarioResponse.From(result.Scenario) with
        {
            ConversionToken = result.ConversionToken
        };
        return CreatedAtAction(
            nameof(GetScenario),
            new { id = result.Scenario.Id },
            response);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<MortgageScenarioResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public ActionResult<MortgageScenarioResponse> GetScenario(Guid id)
    {
        var details = scenarioService.GetScenarioDetails(id);
        if (details is null)
            return NotFound(Error("SCENARIO_NOT_FOUND", "Scenario was not found."));

        return Ok(MortgageScenarioResponse.From(details));
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<MortgageScenarioResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status422UnprocessableEntity)]
    public ActionResult<MortgageScenarioResponse> UpdateScenario(
        Guid id,
        MortgageScenarioRequest request)
    {
        var result = scenarioService.UpdateScenario(id, request);
        if (result is null)
            return NotFound(Error("SCENARIO_NOT_FOUND", "Scenario was not found."));

        if (result.Scenario is null)
        {
            return UnprocessableEntity(Error(
                result.ErrorCode ?? "VALIDATION_FAILED",
                result.ErrorMessage ?? "Scenario data failed validation.",
                result.Validation.Issues));
        }

        return Ok(MortgageScenarioResponse.From(result.Scenario));
    }

    [HttpPost("{id:guid}/offers")]
    [ProducesResponseType<MortgageScenarioOffersResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status422UnprocessableEntity)]
    public ActionResult<MortgageScenarioOffersResponse> GenerateOffers(Guid id)
    {
        var result = scenarioService.GenerateOffers(id);
        if (result is null)
            return NotFound(Error("SCENARIO_NOT_FOUND", "Scenario was not found."));

        if (!result.Validation.IsValid || result.ErrorCode is not null)
        {
            return UnprocessableEntity(Error(
                result.ErrorCode ?? "VALIDATION_FAILED",
                result.ErrorMessage ?? "Scenario data failed validation.",
                result.Validation.Issues));
        }

        if (result.Offers.Count == 0)
        {
            return Conflict(Error(
                "OFFERS_UNAVAILABLE",
                "No indicative offers are available for this scenario."));
        }

        return Ok(MortgageScenarioOffersResponse.From(id, result.AssessedOffers));
    }

    [HttpGet("{id:guid}/offers/{offerId:guid}/amortization")]
    [ProducesResponseType<MortgageAmortizationSchedule.Schedule>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public ActionResult<MortgageAmortizationSchedule.Schedule> GetOfferAmortization(
        Guid id, Guid offerId)
    {
        var details = scenarioService.GetScenarioDetails(id);
        if (details is null)
            return NotFound(Error("SCENARIO_NOT_FOUND", "Scenario was not found."));

        // Search the server-stored current offers only: never accept a rate or
        // monthly payment from the frontend for an educational calculation.
        var offer = details.AssessedOffers
            .Select(x => x.Offer)
            .SingleOrDefault(x => x.Id == offerId);
        if (offer is null)
            return NotFound(Error("OFFER_NOT_FOUND", "This offer is no longer part of the scenario. Generate current offers."));

        return Ok(MortgageAmortizationSchedule.Create(offer));
    }

    private static ApiErrorResponse Error(
        string code,
        string message,
        IReadOnlyList<ValidationIssue>? issues = null) =>
        new(code, message, issues ?? []);
}
