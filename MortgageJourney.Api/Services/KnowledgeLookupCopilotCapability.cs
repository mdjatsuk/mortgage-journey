using MortgageJourney.Api.Dtos;

namespace MortgageJourney.Api.Services;

public sealed class KnowledgeLookupCopilotCapability(
    IKnowledgeService knowledgeService) : ICopilotCapability
{
    public string Name => "knowledge.lookup";

    public CopilotCapabilityResponse Execute(
        CopilotInteractionRequest request,
        CopilotCapabilityContext context)
    {
        var article = knowledgeService.GetTopic(request.Message);
        if (article is null)
        {
            return new CopilotCapabilityResponse(
                "I don't have a supported knowledge article for that topic.",
                [],
                [],
                null);
        }

        IReadOnlyList<CopilotUiAction> actions = context.ScenarioId is Guid scenarioId
            ? [new CopilotUiAction(
                "view_scenario",
                "View this scenario",
                scenarioId)]
            : [];

        return new CopilotCapabilityResponse(
            $"{article.Title}: {article.Explanation}",
            actions,
            [],
            null);
    }
}
