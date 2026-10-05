using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public interface IApplicationProgressService
{
    IReadOnlyList<string> GetMissingFields(MortgageApplication application);

    int GetCompletionPercentage(MortgageApplication application);

    string GetCurrentStep(MortgageApplication application);

    UiAction GetNextUiAction(MortgageApplication application);

    ApplicationProgress GetProgress(MortgageApplication application);
}
