using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;
using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Services;

namespace MortgageJourney.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/copilot")]
public sealed class CopilotController(
    IMortgageCopilotOrchestrator orchestrator) : ControllerBase
{
    [HttpPost("interactions")]
    [EnableRateLimiting("copilot")]
    [ProducesResponseType<CopilotInteractionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<CopilotInteractionResponse>> Interact(
        CopilotInteractionRequest request,
        CancellationToken cancellationToken)
    {
        var isAuthenticated = User.Identity?.IsAuthenticated == true;
        var caller = new CopilotCallerContext(
            isAuthenticated
                ? CopilotAudience.AuthenticatedApplication
                : CopilotAudience.Guest,
            isAuthenticated ? User.FindFirstValue("sub") : null);
        caller = caller with { ApplicationId = request.ApplicationId };

        var result = await orchestrator.HandleAsync(request, caller, cancellationToken);
        if (result.Response is not null)
            return Ok(result.Response);

        var error = new ApiErrorResponse(
            result.ErrorCode ?? "COPILOT_INTERACTION_FAILED",
            result.ErrorMessage ?? "Copilot interaction could not be completed.",
            []);
        return result.HttpStatusCode switch
        {
            StatusCodes.Status400BadRequest => BadRequest(error),
            StatusCodes.Status401Unauthorized => Unauthorized(error),
            StatusCodes.Status403Forbidden => StatusCode(StatusCodes.Status403Forbidden, error),
            StatusCodes.Status404NotFound => NotFound(error),
            StatusCodes.Status422UnprocessableEntity => UnprocessableEntity(error),
            StatusCodes.Status502BadGateway => StatusCode(StatusCodes.Status502BadGateway, error),
            StatusCodes.Status503ServiceUnavailable => StatusCode(StatusCodes.Status503ServiceUnavailable, error),
            StatusCodes.Status504GatewayTimeout => StatusCode(StatusCodes.Status504GatewayTimeout, error),
            _ => StatusCode(StatusCodes.Status500InternalServerError, error)
        };
    }
}
