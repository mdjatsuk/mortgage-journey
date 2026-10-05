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

    public ApplicationsController(IApplicationService applicationService)
    {
        _applicationService = applicationService;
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