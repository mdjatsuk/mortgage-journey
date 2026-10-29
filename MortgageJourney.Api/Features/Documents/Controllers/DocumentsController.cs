using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Services;

namespace MortgageJourney.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/applications")]
public class DocumentsController(DocumentIntelligenceService documentService) : ControllerBase
{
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
        var result = await documentService.UploadAsync(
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
        var result = documentService.List(id, CurrentUserId);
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
        var result = documentService.Get(id, documentId, CurrentUserId);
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
        var result = await documentService.AnalyzeAsync(
            id,
            documentId,
            CurrentUserId,
            cancellationToken);
        return result.Value is not null
            ? Ok(result.Value)
            : DocumentError(result);
    }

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
