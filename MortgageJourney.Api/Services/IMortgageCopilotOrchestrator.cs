using MortgageJourney.Api.Dtos;

namespace MortgageJourney.Api.Services;

public interface IMortgageCopilotOrchestrator
{
    CopilotOrchestrationResult Handle(
        CopilotInteractionRequest request,
        CopilotCallerContext caller);
}

public sealed record CopilotCallerContext(
    CopilotAudience Audience,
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
