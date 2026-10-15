using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public interface ICopilotCapability
{
    string Name { get; }

    CopilotCapabilityResponse? Execute(
        CopilotInteractionRequest request,
        CopilotCapabilityContext context);
}

public sealed record CopilotCapabilityContext(
    CopilotAudience Audience,
    Guid? ApplicationId,
    Guid? ScenarioId);

public sealed record CopilotCapabilityResponse(
    string Message,
    IReadOnlyList<CopilotUiAction> Actions,
    IReadOnlyList<string> MissingFields,
    ApplicationProgress? Progress);
