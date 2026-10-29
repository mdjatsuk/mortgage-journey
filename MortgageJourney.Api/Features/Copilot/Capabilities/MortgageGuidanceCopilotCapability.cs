using MortgageJourney.Api.Dtos;

namespace MortgageJourney.Api.Services;

public sealed class MortgageGuidanceCopilotCapability(
    IMortgageGuidanceAgent guidanceAgent) : ICopilotCapability
{
    public string Name => "mortgage.guidance";

    public async Task<CopilotCapabilityResponse?> ExecuteAsync(
        CopilotInteractionRequest request,
        CopilotCapabilityContext context,
        CancellationToken cancellationToken)
    {
        var result = await guidanceAgent.AnswerAsync(
            request.Message,
            request.Language,
            context.ScenarioId,
            cancellationToken,
            context.ApplicationId,
            context.UserId);

        IReadOnlyList<CopilotUiAction> actions = context.ScenarioId is Guid scenarioId
            ? [new CopilotUiAction("review_scenario_inputs", "Review scenario inputs", scenarioId)]
            : [];

        return new CopilotCapabilityResponse(
            result.Message ?? string.Empty,
            result.ErrorCode is null ? actions : [],
            [],
            null,
            result.ErrorCode,
            result.ErrorMessage,
            result.HttpStatusCode);
    }
}
