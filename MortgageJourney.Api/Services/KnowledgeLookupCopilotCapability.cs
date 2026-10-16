using MortgageJourney.Api.Dtos;

namespace MortgageJourney.Api.Services;

public sealed class KnowledgeLookupCopilotCapability(
    IKnowledgeService knowledgeService) : ICopilotCapability
{
    public string Name => "knowledge.lookup";

    public Task<CopilotCapabilityResponse?> ExecuteAsync(
        CopilotInteractionRequest request,
        CopilotCapabilityContext context,
        CancellationToken cancellationToken)
    {
        var article = knowledgeService.GetTopic(request.Message);
        if (article is null)
        {
            return Task.FromResult<CopilotCapabilityResponse?>(new CopilotCapabilityResponse(
                "I don't have a supported knowledge article for that topic.",
                [],
                [],
                null));
        }

        IReadOnlyList<CopilotUiAction> actions = context.ScenarioId is Guid scenarioId
            ? [new CopilotUiAction(
                "view_scenario",
                "View this scenario",
                scenarioId)]
            : [];

        return Task.FromResult<CopilotCapabilityResponse?>(new CopilotCapabilityResponse(
            $"{article.Title}: {article.Explanation}",
            actions,
            [],
            null));
    }
}
