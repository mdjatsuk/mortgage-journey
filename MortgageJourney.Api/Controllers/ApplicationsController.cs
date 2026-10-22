using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using MortgageJourney.Api.Models;
using MortgageJourney.Api.Services;
using MortgageJourney.Api.Dtos;

namespace MortgageJourney.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/applications")]
public class ApplicationsController : ControllerBase
{
    private readonly IApplicationToolService _applicationToolService;
    private readonly IApplicationProgressService _progressService;
    private readonly IMortgageScenarioService _scenarioService;
    private readonly DocumentIntelligenceService _documentService;
    private readonly IApplicationReviewService _reviewService;

    public ApplicationsController(
        IApplicationToolService applicationToolService,
        IApplicationProgressService progressService,
        IMortgageScenarioService scenarioService,
        DocumentIntelligenceService documentService,
        IApplicationReviewService reviewService)
    {
        _applicationToolService = applicationToolService;
        _progressService = progressService;
        _scenarioService = scenarioService;
        _documentService = documentService;
        _reviewService = reviewService;
    }

    [HttpPost("{id:guid}/documents")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [ProducesResponseType<DocumentMetadataResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<DocumentMetadataResponse>> UploadDocument(
        Guid id,
        [FromForm(Name = "file"), System.ComponentModel.DataAnnotations.Required] IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (file is null)
            return BadRequest(Error("DOCUMENT_FILE_REQUIRED", "A file field is required."));

        using var content = file.OpenReadStream();
        var result = await _documentService.UploadAsync(
            id,
            CurrentUserId,
            file.ContentType.Split(';', 2)[0].Trim(),
            file.Length,
            content,
            cancellationToken);
        if (result.Value is not null)
            return CreatedAtAction(
                nameof(GetDocument),
                new { id, documentId = result.Value.DocumentId },
                result.Value);
        return DocumentError(result);
    }

    [HttpGet("{id:guid}/documents")]
    [ProducesResponseType<IReadOnlyList<DocumentMetadataResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public ActionResult<IReadOnlyList<DocumentMetadataResponse>> GetDocuments(Guid id)
    {
        var result = _documentService.List(id, CurrentUserId);
        return result.Value is not null
            ? Ok(result.Value)
            : DocumentError(result);
    }

    [HttpGet("{id:guid}/documents/{documentId:guid}")]
    [ProducesResponseType<ApplicationDocumentDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public ActionResult<ApplicationDocumentDetailResponse> GetDocument(
        Guid id,
        Guid documentId)
    {
        var result = _documentService.Get(id, documentId, CurrentUserId);
        return result.Value is not null
            ? Ok(result.Value)
            : DocumentError(result);
    }

    [HttpPost("{id:guid}/documents/{documentId:guid}/analyze")]
    [ProducesResponseType<DocumentAnalysisResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status502BadGateway)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status504GatewayTimeout)]
    public async Task<ActionResult<DocumentAnalysisResponse>> AnalyzeDocument(
        Guid id,
        Guid documentId,
        CancellationToken cancellationToken)
    {
        var result = await _documentService.AnalyzeAsync(
            id,
            documentId,
            CurrentUserId,
            cancellationToken);
        return result.Value is not null
            ? Ok(result.Value)
            : DocumentError(result);
    }

    /// <summary>Creates a personal application from an authorized guest scenario.</summary>
    [HttpPost("from-scenario")]
    [ProducesResponseType<ApplicationResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public ActionResult<ApplicationResponse> CreateFromScenario(
        ConvertMortgageScenarioRequest request)
    {
        var result = _scenarioService.ConvertToApplication(
            request.ScenarioId,
            request.ConversionToken,
            CurrentUserId);

        if (result.Application is null)
        {
            var error = Error(
                result.ErrorCode ?? "SCENARIO_CONVERSION_FAILED",
                result.ErrorMessage ?? "The scenario could not be converted.",
                result.Issues);
            return result.ErrorCode switch
            {
                "SCENARIO_NOT_FOUND" => NotFound(error),
                "SCENARIO_ALREADY_CONVERTED" => Conflict(error),
                _ => BadRequest(error)
            };
        }

        var response = ToResponse(result.Application);
        return CreatedAtAction(nameof(GetApplication), new { id = result.Application.Id }, response);
    }

    [HttpPost]
    [ProducesResponseType<ApplicationResponse>(StatusCodes.Status201Created)]
    public ActionResult<ApplicationResponse> CreateApplication()
    {
        var application = _applicationToolService.CreateApplication(CurrentUserId);
        var response = ToResponse(application);
        return CreatedAtAction(nameof(GetApplication), new { id = application.Id }, response);
    }

    [HttpGet("{id}")]
    [ProducesResponseType<ApplicationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public ActionResult<ApplicationResponse> GetApplication(Guid id)
    {
        var application = _applicationToolService.GetApplicationState(id, CurrentUserId);
        if (application == null) return NotFound(Error("APPLICATION_NOT_FOUND", "Application was not found."));
        return Ok(ToResponse(application));
    }

    [HttpGet("{id:guid}/review")]
    [ProducesResponseType<ApplicationReviewResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public ActionResult<ApplicationReviewResponse> GetReview(Guid id)
    {
        var review = _reviewService.GetReview(id, CurrentUserId);
        return review is null
            ? NotFound(Error("APPLICATION_NOT_FOUND", "Application was not found."))
            : Ok(review);
    }

    [HttpGet("{id}/missing-fields")]
    [ProducesResponseType<MissingFieldsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public ActionResult<MissingFieldsResponse> GetMissingFields(Guid id)
    {
        var validation = _applicationToolService.ValidateApplication(id, CurrentUserId);
        if (validation is null)
            return NotFound(Error("APPLICATION_NOT_FOUND", "Application was not found."));

        var missingFields = validation.Issues
            .Where(issue => issue.Code.StartsWith("MISSING_", StringComparison.Ordinal))
            .Select(issue => issue.Field)
            .ToArray();
        return Ok(new MissingFieldsResponse(validation.IsValid, missingFields));
    }

    [HttpGet("{id}/validation")]
    [ProducesResponseType<ValidationResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public ActionResult<ValidationResult> ValidateApplication(Guid id)
    {
        var validation = _applicationToolService.ValidateApplication(id, CurrentUserId);
        if (validation is null)
            return NotFound(Error("APPLICATION_NOT_FOUND", "Application was not found."));

        return Ok(validation);
    }

    [HttpPost("{id}/offers")]
    [ProducesResponseType<IReadOnlyList<MortgageOfferResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public ActionResult<IReadOnlyList<MortgageOfferResponse>> GenerateOffers(Guid id)
    {
        var result = _applicationToolService.GenerateOffers(id, CurrentUserId);
        if (result is null)
            return NotFound(Error("APPLICATION_NOT_FOUND", "Application was not found."));
        if (result.ErrorCode is not null)
        {
            var error = Error(
                result.ErrorCode,
                result.ErrorMessage ?? "Offer generation failed.",
                result.Validation.Issues);
            return result.ErrorCode == "INVALID_SUBMISSION_STATE"
                ? Conflict(error)
                : UnprocessableEntity(error);
        }
        if (!result.Validation.IsValid)
        {
            return UnprocessableEntity(Error(
                "VALIDATION_FAILED",
                "Application data failed validation.",
                result.Validation.Issues));
        }

        return Ok(result.Offers.Select(MortgageOfferResponse.From).ToArray());
    }

    [HttpGet("{id}/offers")]
    [ProducesResponseType<IReadOnlyList<MortgageOfferResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public ActionResult<IReadOnlyList<MortgageOfferResponse>> GetOffers(Guid id)
    {
        var offers = _applicationToolService.GetOffers(id, CurrentUserId);
        if (offers is null)
            return NotFound(Error("APPLICATION_NOT_FOUND", "Application was not found."));
        if (offers.Count == 0)
            return Conflict(Error("OFFERS_UNAVAILABLE", "Offers have not been generated for this application."));

        return Ok(offers.Select(MortgageOfferResponse.From).ToArray());
    }

    [HttpPut("{id:guid}/selected-offer")]
    [ProducesResponseType<ApplicationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status422UnprocessableEntity)]
    public ActionResult<ApplicationResponse> SelectOffer(
        Guid id,
        SelectApplicationOfferRequest request)
    {
        var result = _applicationToolService.SelectOffer(id, CurrentUserId, request.OfferId);
        return GetUpdateActionResult(result);
    }

    [HttpGet("{id}/recommendation")]
    [ProducesResponseType<MortgageRecommendationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public ActionResult<MortgageRecommendationResponse> GetRecommendation(Guid id)
    {
        var result = _applicationToolService.GetRecommendation(id, CurrentUserId);
        if (result is null)
            return NotFound(Error("APPLICATION_NOT_FOUND", "Application was not found."));
        if (result.Recommendation is not null)
            return Ok(MortgageRecommendationResponse.From(result.Recommendation));

        return result.ErrorCode is "OFFERS_UNAVAILABLE" or "INVALID_SUBMISSION_STATE"
            ? Conflict(Error(result.ErrorCode, result.ErrorMessage ?? "Offers are unavailable."))
            : UnprocessableEntity(Error(
                result.ErrorCode ?? "NO_ELIGIBLE_OFFERS",
                result.ErrorMessage ?? "No eligible offers are available."));
    }

    [HttpGet("{id}/summary")]
    [ProducesResponseType<ApplicationSummaryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public ActionResult<ApplicationSummaryResponse> GetSummary(Guid id)
    {
        var summary = _applicationToolService.GetSummary(id, CurrentUserId);
        if (summary is null)
            return NotFound(Error("APPLICATION_NOT_FOUND", "Application was not found."));

        return Ok(summary);
    }

    [HttpPost("{id}/simulate")]
    [ProducesResponseType<ScenarioSimulationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public ActionResult<ScenarioSimulationResponse> Simulate(
        Guid id,
        ScenarioSimulationRequest request)
    {
        var result = _applicationToolService.SimulateScenario(id, CurrentUserId, request);
        if (result is null)
            return NotFound(Error("APPLICATION_NOT_FOUND", "Application was not found."));
        if (result.Simulation is null)
        {
            return UnprocessableEntity(Error(
                result.ErrorCode ?? "INVALID_SIMULATION",
                result.ErrorMessage ?? "The requested scenario is invalid.",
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
    public ActionResult<ApplicationSubmissionConfirmation> SubmitApplication(
        Guid id,
        SubmitApplicationRequest request)
    {
        var result = _applicationToolService.SubmitApplication(id, CurrentUserId, request);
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
            "SUBMISSION_CONFIRMATION_REQUIRED" or "DOCUMENT_WARNINGS_ACKNOWLEDGEMENT_REQUIRED" =>
                BadRequest(error),
            "APPLICATION_INCOMPLETE" or "VALIDATION_FAILED" => UnprocessableEntity(error),
            "OFFERS_UNAVAILABLE" or "INVALID_SUBMISSION_STATE" or "OFFER_SELECTION_REQUIRED" =>
                Conflict(error),
            _ => Conflict(error)
        };
    }

    [HttpPut("{id}/personal-info")]
    [ProducesResponseType<ApplicationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status422UnprocessableEntity)]
    public ActionResult<ApplicationResponse> UpdatePersonalInfo(
        Guid id,
        PersonalInfoRequest request)
    {
        var result = _applicationToolService.UpdatePersonalInfo(id, CurrentUserId, request);
        return GetUpdateActionResult(result);
    }

    [HttpPut("{id}/employment")]
    [ProducesResponseType<ApplicationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status422UnprocessableEntity)]
    public ActionResult<ApplicationResponse> UpdateEmploymentInfo(
        Guid id,
        EmploymentInfoRequest request)
    {
        var result = _applicationToolService.UpdateEmployment(id, CurrentUserId, request);
        return GetUpdateActionResult(result);
    }

    [HttpPut("{id}/financial-info")]
    [ProducesResponseType<ApplicationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status422UnprocessableEntity)]
    public ActionResult<ApplicationResponse> UpdateFinancialInfo(
        Guid id,
        FinancialInfoRequest request)
    {
        var result = _applicationToolService.UpdateFinancialInfo(id, CurrentUserId, request);
        return GetUpdateActionResult(result);
    }

    [HttpPut("{id}/property")]
    [ProducesResponseType<ApplicationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status422UnprocessableEntity)]
    public ActionResult<ApplicationResponse> UpdatePropertyInfo(
        Guid id,
        PropertyInfoRequest request)
    {
        var result = _applicationToolService.UpdateProperty(id, CurrentUserId, request);
        return GetUpdateActionResult(result);
    }

    private ActionResult<ApplicationResponse> GetUpdateActionResult(ApplicationUpdateResult? result)
    {
        if (result is null)
            return NotFound(Error("APPLICATION_NOT_FOUND", "Application was not found."));

        if (result.ErrorCode == "INVALID_SUBMISSION_STATE")
            return Conflict(Error(result.ErrorCode, result.ErrorMessage ?? "Application state conflict."));
        return result.Application is null
            ? UnprocessableEntity(Error(
                result.ErrorCode ?? "VALIDATION_FAILED",
                result.ErrorMessage ?? "Section data failed validation.",
                result.Validation.Issues))
            : Ok(ToResponse(result.Application));
    }

    private ApplicationResponse ToResponse(MortgageApplication application) =>
        ApplicationResponse.From(application, _progressService.GetCurrentStep(application));

    private string CurrentUserId =>
        User.FindFirstValue("sub")
        ?? throw new InvalidOperationException("The authenticated subject claim is missing.");

    private static ApiErrorResponse Error(
        string code,
        string message,
        IReadOnlyList<ValidationIssue>? issues = null) =>
        new(code, message, issues ?? []);

    private ActionResult DocumentError<T>(DocumentOperationResult<T> result)
        where T : class =>
        StatusCode(
            result.HttpStatusCode ?? StatusCodes.Status500InternalServerError,
            Error(
                result.ErrorCode ?? "DOCUMENT_OPERATION_FAILED",
                result.ErrorMessage ?? "The document operation failed."));
}