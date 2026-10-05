using Microsoft.AspNetCore.Mvc;
using MortgageJourney.Api.Models;
using MortgageJourney.Api.Services;
using MortgageJourney.Api.Dtos;

namespace MortgageJourney.Api.Controllers;

[ApiController]
[Route("api/applications")]
public class ApplicationsController : ControllerBase
{
    private readonly IApplicationToolService _applicationToolService;

    public ApplicationsController(IApplicationToolService applicationToolService)
    {
        _applicationToolService = applicationToolService;
    }

    [HttpPost]
    public ActionResult<MortgageApplication> CreateApplication()
    {
        var application = _applicationToolService.CreateApplication();
        return Ok(application);
    }

    [HttpGet("{id}")]
    public ActionResult<MortgageApplication> GetApplication(Guid id)
    {
        var application = _applicationToolService.GetApplicationState(id);
        if (application == null) return NotFound(Error("APPLICATION_NOT_FOUND", "Application was not found."));
        return Ok(application);
    }

    [HttpGet("{id}/missing-fields")]
    [ProducesResponseType<MissingFieldsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public ActionResult<MissingFieldsResponse> GetMissingFields(Guid id)
    {
        var missingFields = _applicationToolService.GetMissingFields(id);
        if (missingFields is null)
            return NotFound(Error("APPLICATION_NOT_FOUND", "Application was not found."));

        return Ok(new MissingFieldsResponse(missingFields.Count == 0, missingFields));
    }

    [HttpGet("{id}/validation")]
    [ProducesResponseType<ValidationResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public ActionResult<ValidationResult> ValidateApplication(Guid id)
    {
        var validation = _applicationToolService.ValidateApplication(id);
        if (validation is null)
            return NotFound(Error("APPLICATION_NOT_FOUND", "Application was not found."));

        return Ok(validation);
    }

    [HttpPost("{id}/offers")]
    [ProducesResponseType<IReadOnlyList<MortgageOffer>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public ActionResult<IReadOnlyList<MortgageOffer>> GenerateOffers(Guid id)
    {
        var result = _applicationToolService.GenerateOffers(id);
        if (result is null)
            return NotFound(Error("APPLICATION_NOT_FOUND", "Application was not found."));
        if (!result.Validation.IsValid)
            return BadRequest(ValidationError(result.Validation));

        return Ok(result.Offers);
    }

    [HttpGet("{id}/offers")]
    [ProducesResponseType<IReadOnlyList<MortgageOffer>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public ActionResult<IReadOnlyList<MortgageOffer>> GetOffers(Guid id)
    {
        var offers = _applicationToolService.CompareOffers(id);
        if (offers is null)
            return NotFound(Error("APPLICATION_NOT_FOUND", "Application was not found."));
        if (offers.Count == 0)
            return Conflict(Error("OFFERS_UNAVAILABLE", "Offers have not been generated for this application."));

        return Ok(offers);
    }

    [HttpGet("{id}/recommendation")]
    [ProducesResponseType<MortgageRecommendation>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public ActionResult<MortgageRecommendation> GetRecommendation(Guid id)
    {
        var result = _applicationToolService.GetRecommendation(id);
        if (result is null)
            return NotFound(Error("APPLICATION_NOT_FOUND", "Application was not found."));
        if (result.Recommendation is not null) return Ok(result.Recommendation);

        return result.ErrorCode == "OFFERS_NOT_GENERATED"
            ? Conflict(Error("OFFERS_UNAVAILABLE", result.ErrorMessage ?? "Offers are unavailable."))
            : UnprocessableEntity(Error(
                result.ErrorCode ?? "NO_ELIGIBLE_OFFERS",
                result.ErrorMessage ?? "No eligible offers are available."));
    }

    [HttpGet("{id}/summary")]
    [ProducesResponseType<ApplicationSummaryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public ActionResult<ApplicationSummaryResponse> GetSummary(Guid id)
    {
        var summary = _applicationToolService.GetSummary(id);
        if (summary is null)
            return NotFound(Error("APPLICATION_NOT_FOUND", "Application was not found."));

        return Ok(summary);
    }

    [HttpPost("{id}/simulate")]
    [ProducesResponseType<ScenarioSimulationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public ActionResult<ScenarioSimulationResponse> Simulate(
        Guid id,
        ScenarioSimulationRequest request)
    {
        var result = _applicationToolService.SimulateScenario(id, request);
        if (result is null)
            return NotFound(Error("APPLICATION_NOT_FOUND", "Application was not found."));
        if (result.Simulation is null)
        {
            return BadRequest(Error(
                "INVALID_SIMULATION",
                "The requested scenario is invalid.",
                result.Validation.Issues));
        }

        return Ok(result.Simulation);
    }

    [HttpPost("{id}/submit")]
    [ProducesResponseType<ApplicationSubmissionConfirmation>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status422UnprocessableEntity)]
    public ActionResult<ApplicationSubmissionConfirmation> SubmitApplication(Guid id)
    {
        var result = _applicationToolService.SubmitApplication(id);
        if (result is null)
            return NotFound(Error("APPLICATION_NOT_FOUND", "Application was not found."));
        if (result.Confirmation is not null)
            return Ok(result.Confirmation);

        var error = Error(
            result.ErrorCode ?? "INVALID_SUBMISSION_STATE",
            result.ErrorMessage ?? "Application cannot be submitted in its current state.",
            result.Issues);

        return result.ErrorCode switch
        {
            "APPLICATION_INCOMPLETE" => UnprocessableEntity(error),
            "VALIDATION_FAILED" => BadRequest(error),
            "OFFERS_UNAVAILABLE" or "INVALID_SUBMISSION_STATE" => Conflict(error),
            _ => Conflict(error)
        };
    }

    [HttpPut("{id}/personal-info")]
    public ActionResult<MortgageApplication> UpdatePersonalInfo(
        Guid id,
        PersonalInfoRequest request)
    {
        var application = _applicationToolService.UpdatePersonalInfo(id, request);
        if (application == null)
            return NotFound(Error("APPLICATION_NOT_FOUND", "Application was not found."));
        return Ok(application);
    }

    [HttpPut("{id}/employment")]
    public ActionResult<MortgageApplication> UpdateEmploymentInfo(
        Guid id,
        EmploymentInfoRequest request)
    {
        var result = _applicationToolService.UpdateEmployment(id, request);
        return GetUpdateActionResult(result);
    }

    [HttpPut("{id}/financial-info")]
    public ActionResult<MortgageApplication> UpdateFinancialInfo(
        Guid id,
        FinancialInfoRequest request)
    {
        var result = _applicationToolService.UpdateFinancialInfo(id, request);
        return GetUpdateActionResult(result);
    }

    [HttpPut("{id}/property")]
    public ActionResult<MortgageApplication> UpdatePropertyInfo(
        Guid id,
        PropertyInfoRequest request)
    {
        var result = _applicationToolService.UpdateProperty(id, request);
        return GetUpdateActionResult(result);
    }

    private ActionResult<MortgageApplication> GetUpdateActionResult(ApplicationUpdateResult? result)
    {
        if (result is null)
            return NotFound(Error("APPLICATION_NOT_FOUND", "Application was not found."));

        return result.Application is null
            ? BadRequest(ValidationError(result.Validation))
            : Ok(result.Application);
    }

    private static ApiErrorResponse ValidationError(ValidationResult validation)
    {
        var incomplete = validation.Issues.Any(issue =>
            issue.Code.StartsWith("MISSING_", StringComparison.Ordinal));
        return Error(
            incomplete ? "APPLICATION_INCOMPLETE" : "VALIDATION_FAILED",
            incomplete
                ? "Complete all required application fields before continuing."
                : "Application data failed validation.",
            validation.Issues);
    }

    private static ApiErrorResponse Error(
        string code,
        string message,
        IReadOnlyList<ValidationIssue>? issues = null) =>
        new(code, message, issues ?? []);
}