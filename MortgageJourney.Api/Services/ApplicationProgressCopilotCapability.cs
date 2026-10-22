using MortgageJourney.Api.Dtos;

namespace MortgageJourney.Api.Services;

public sealed class ApplicationProgressCopilotCapability(
    ICopilotService copilotService) : ICopilotCapability
{
    public string Name => "application.progress";

    public Task<CopilotCapabilityResponse?> ExecuteAsync(
        CopilotInteractionRequest request,
        CopilotCapabilityContext context,
        CancellationToken cancellationToken)
    {
        var response = copilotService.GetResponse(
            context.ApplicationId!.Value,
            context.UserId!);
        if (response is null)
            return Task.FromResult<CopilotCapabilityResponse?>(null);

        return Task.FromResult<CopilotCapabilityResponse?>(new CopilotCapabilityResponse(
            response.Message,
            [
                new CopilotUiAction(
                    "application_step",
                    response.UiAction.ToString(),
                    ApplicationAction: response.UiAction)
            ],
            response.MissingFields,
            response.Progress));
    }
}
