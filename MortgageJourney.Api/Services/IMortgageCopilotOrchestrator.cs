using MortgageJourney.Api.Dtos;

namespace MortgageJourney.Api.Services;

public interface IMortgageCopilotOrchestrator
{
    Task<CopilotOrchestrationResult> HandleAsync(
        CopilotInteractionRequest request,
        CopilotCallerContext caller,
        CancellationToken cancellationToken);
}

public sealed record CopilotCallerContext(
    CopilotAudience Audience,
    string? UserId = null,
    Guid? ApplicationId = null);

public enum CopilotAudience
{
    Guest,
    AuthenticatedApplication
}

public sealed record CopilotOrchestrationResult(
    CopilotInteractionResponse? Response,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    int? HttpStatusCode = null);
