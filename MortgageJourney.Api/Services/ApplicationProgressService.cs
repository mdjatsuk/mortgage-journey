using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed class ApplicationProgressService(IValidationService validationService)
    : IApplicationProgressService
{
    private const int RequiredFieldCount = 13;

    public IReadOnlyList<string> GetMissingFields(MortgageApplication application)
    {
        return validationService.GetMissingFields(application);
    }

    public int GetCompletionPercentage(MortgageApplication application)
    {
        var missingCount = GetMissingFields(application).Count;
        var completedFieldCount = Math.Clamp(RequiredFieldCount - missingCount, 0, RequiredFieldCount);
        return completedFieldCount * 100 / RequiredFieldCount;
    }

    public UiAction GetNextUiAction(MortgageApplication application)
    {
        var missingFields = GetMissingFields(application);
        if (missingFields.Any(field => field.StartsWith("personalInfo.", StringComparison.Ordinal)))
            return UiAction.ShowPersonalInfo;
        if (missingFields.Any(field => field.StartsWith("employmentInfo.", StringComparison.Ordinal)))
            return UiAction.ShowEmployment;
        if (missingFields.Any(field => field.StartsWith("financialInfo.", StringComparison.Ordinal)))
            return UiAction.ShowFinancialInfo;
        if (missingFields.Any(field => field.StartsWith("propertyInfo.", StringComparison.Ordinal)))
            return UiAction.ShowProperty;

        if (application.Status == ApplicationStatus.Submitted)
            return UiAction.ShowReview;
        if (application.Recommendation is not null)
            return UiAction.ShowRecommendation;
        if (application.Offers.Count > 0)
            return UiAction.ShowComparison;

        return UiAction.ShowOffers;
    }

    public ApplicationProgress GetProgress(MortgageApplication application)
    {
        return new ApplicationProgress(
            GetCompletionPercentage(application),
            application.CurrentStep,
            application.Status);
    }
}
