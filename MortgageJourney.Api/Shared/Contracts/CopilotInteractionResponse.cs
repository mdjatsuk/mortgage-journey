using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Dtos;

public sealed record CopilotUiAction(
    string Type,
    string Label,
    Guid? ScenarioId = null,
    UiAction? ApplicationAction = null);

public sealed record CopilotInteractionResponse(
    Guid RequestId,
    string Capability,
    string Audience,
    string Message,
    IReadOnlyList<CopilotUiAction> Actions,
    IReadOnlyList<string> MissingFields,
    ApplicationProgress? Progress);
