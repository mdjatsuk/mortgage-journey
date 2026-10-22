using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public interface ICopilotCapability
{
    string Name { get; }

    Task<CopilotCapabilityResponse?> ExecuteAsync(
        CopilotInteractionRequest request,
        CopilotCapabilityContext context,
        CancellationToken cancellationToken);
}

public sealed record CopilotCapabilityContext(
    CopilotAudience Audience,
    string? UserId,
    Guid? ApplicationId,
    Guid? ScenarioId);

public sealed record CopilotCapabilityResponse(
    string Message,
    IReadOnlyList<CopilotUiAction> Actions,
    IReadOnlyList<string> MissingFields,
    ApplicationProgress? Progress,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    int? HttpStatusCode = null);
