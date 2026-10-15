using MortgageJourney.Api.Dtos;

namespace MortgageJourney.Api.Services;

public sealed class ApplicationProgressCopilotCapability(
    ICopilotService copilotService) : ICopilotCapability
{
    public string Name => "application.progress";

    public CopilotCapabilityResponse? Execute(
        CopilotInteractionRequest request,
        CopilotCapabilityContext context)
    {
        var response = copilotService.GetResponse(context.ApplicationId!.Value);
        if (response is null)
            return null;

        return new CopilotCapabilityResponse(
            response.Message,
            [
                new CopilotUiAction(
                    "application_step",
                    response.UiAction.ToString(),
                    ApplicationAction: response.UiAction)
            ],
            response.MissingFields,
            response.Progress);
    }
}
