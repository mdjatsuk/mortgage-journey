using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed class PlaceholderCopilotService(
    IApplicationToolService applicationToolService,
    IApplicationProgressService progressService) : ICopilotService
{
    public CopilotResponse? GetResponse(Guid applicationId, string ownerUserId)
    {
        var application = applicationToolService.GetApplicationState(applicationId, ownerUserId);
        if (application is null)
            return null;

        var progress = progressService.GetProgress(application);
        var missingFields = progressService.GetMissingFields(application);
        var nextAction = progressService.GetNextUiAction(application);

        var message = missingFields.Count == 0
            ? nextAction switch
            {
                UiAction.ShowOffers => "Your application is complete. Generate simulated mortgage offers to compare options.",
                UiAction.ShowComparison => "Your simulated offers are ready to compare.",
                UiAction.ShowRecommendation => "A deterministic recommendation is available based on the generated offers.",
                UiAction.ShowReview => "Your application has been submitted for review.",
                _ => "Your application is complete."
            }
            : $"To continue, please provide {missingFields.Count} missing application field(s).";

        return new CopilotResponse
        {
            Message = message,
            UiAction = nextAction,
            MissingFields = missingFields,
            Progress = progress
        };
    }
}
