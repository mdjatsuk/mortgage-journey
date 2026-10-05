using Microsoft.AspNetCore.Mvc;
using MortgageJourney.Api.Models;
using MortgageJourney.Api.Services;
using MortgageJourney.Api.Dtos;

namespace MortgageJourney.Api.Controllers;

[ApiController]
[Route("api/applications")]
public class ApplicationsController : ControllerBase
{
    private readonly IApplicationService _applicationService;
    private readonly IOfferService _offerService;
    private readonly IRecommendationService _recommendationService;
    private readonly IApplicationSummaryService _summaryService;
    private readonly IScenarioSimulationService _scenarioSimulationService;

    public ApplicationsController(
        IApplicationService applicationService,
        IOfferService offerService,
        IRecommendationService recommendationService,
        IApplicationSummaryService summaryService,
        IScenarioSimulationService scenarioSimulationService)
    {
        _applicationService = applicationService;
        _offerService = offerService;
        _recommendationService = recommendationService;
        _summaryService = summaryService;
        _scenarioSimulationService = scenarioSimulationService;
    }

    [HttpPost]
    public ActionResult<MortgageApplication> CreateApplication()
    {
        var application = _applicationService.CreateApplication();
        return Ok(application);
    }

    [HttpGet("{id}")]
    public ActionResult<MortgageApplication> GetApplication(Guid id)
    {
        var application = _applicationService.GetApplication(id);
        if (application == null) return NotFound();
        return Ok(application);
    }

    [HttpGet("{id}/missing-fields")]
    [ProducesResponseType<MissingFieldsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<MissingFieldsResponse> GetMissingFields(Guid id)
    {
        var missingFields = _applicationService.GetMissingFields(id);
        if (missingFields is null) return NotFound();

        return Ok(new MissingFieldsResponse(missingFields.Count == 0, missingFields));
    }

    [HttpGet("{id}/validation")]
    [ProducesResponseType<ValidationResult>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<ValidationResult> ValidateApplication(Guid id)
    {
        var validation = _applicationService.Validate(id);
        if (validation is null) return NotFound();

        return Ok(validation);
    }

    [HttpPost("{id}/offers")]
    [ProducesResponseType<IReadOnlyList<MortgageOffer>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationResult>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<IReadOnlyList<MortgageOffer>> GenerateOffers(Guid id)
    {
        var result = _offerService.GenerateOffers(id);
        if (result is null) return NotFound();
        if (!result.Validation.IsValid) return BadRequest(result.Validation);

        return Ok(result.Offers);
    }

    [HttpGet("{id}/offers")]
    [ProducesResponseType<IReadOnlyList<MortgageOffer>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<IReadOnlyList<MortgageOffer>> GetOffers(Guid id)
    {
        var offers = _offerService.GetOffers(id);
        if (offers is null) return NotFound();

        return Ok(offers);
    }

    [HttpGet("{id}/recommendation")]
    [ProducesResponseType<MortgageRecommendation>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<MortgageRecommendation> GetRecommendation(Guid id)
    {
        var result = _recommendationService.GetRecommendation(id);
        if (result is null) return NotFound();
        if (result.Recommendation is not null) return Ok(result.Recommendation);

        return result.ErrorCode == "OFFERS_NOT_GENERATED"
            ? Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = result.ErrorCode,
                Detail = result.ErrorMessage
            })
            : UnprocessableEntity(new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Title = result.ErrorCode,
                Detail = result.ErrorMessage
            });
    }

    [HttpGet("{id}/summary")]
    [ProducesResponseType<ApplicationSummaryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<ApplicationSummaryResponse> GetSummary(Guid id)
    {
        var summary = _summaryService.GetSummary(id);
        if (summary is null) return NotFound();

        return Ok(summary);
    }

    [HttpPost("{id}/simulate")]
    [ProducesResponseType<ScenarioSimulationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationResult>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<ScenarioSimulationResponse> Simulate(
        Guid id,
        ScenarioSimulationRequest request)
    {
        var result = _scenarioSimulationService.Simulate(id, request);
        if (result is null) return NotFound();
        if (result.Simulation is null) return BadRequest(result.Validation);

        return Ok(result.Simulation);
    }

    [HttpPut("{id}/personal-info")]
    public ActionResult<MortgageApplication> UpdatePersonalInfo(
        Guid id,
        PersonalInfoRequest request)
    {
        var application = _applicationService.UpdatePersonalInfo(id, request);
        if (application == null) return NotFound();
        return Ok(application);
    }

    [HttpPut("{id}/employment")]
    public ActionResult<MortgageApplication> UpdateEmploymentInfo(
        Guid id,
        EmploymentInfoRequest request)
    {
        var result = _applicationService.UpdateEmploymentInfo(id, request);
        return GetUpdateActionResult(result);
    }

    [HttpPut("{id}/financial-info")]
    public ActionResult<MortgageApplication> UpdateFinancialInfo(
        Guid id,
        FinancialInfoRequest request)
    {
        var result = _applicationService.UpdateFinancialInfo(id, request);
        return GetUpdateActionResult(result);
    }

    [HttpPut("{id}/property")]
    public ActionResult<MortgageApplication> UpdatePropertyInfo(
        Guid id,
        PropertyInfoRequest request)
    {
        var result = _applicationService.UpdatePropertyInfo(id, request);
        return GetUpdateActionResult(result);
    }

    private ActionResult<MortgageApplication> GetUpdateActionResult(ApplicationUpdateResult? result)
    {
        if (result is null)
            return NotFound();

        return result.Application is null
            ? BadRequest(result.Validation)
            : Ok(result.Application);
    }
}