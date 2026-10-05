using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed class ApplicationProgressService(IValidationService validationService)
    : IApplicationProgressService
{
    private static readonly HashSet<string> RequiredFields =
    [
        "personalInfo.firstName",
        "personalInfo.lastName",
        "personalInfo.birthDate",
        "personalInfo.email",
        "personalInfo.phone",
        "personalInfo.maritalStatus",
        "employmentInfo.employmentType",
        "employmentInfo.monthlyNetIncome",
        "financialInfo.existingLoanPayments",
        "propertyInfo.propertyType",
        "propertyInfo.location",
        "propertyInfo.propertyPrice",
        "propertyInfo.downPayment"
    ];

    public IReadOnlyList<string> GetMissingFields(MortgageApplication application)
    {
        return validationService.GetMissingFields(application);
    }

    public int GetCompletionPercentage(MortgageApplication application)
    {
        var invalidRequiredFieldCount = validationService.Validate(application).Issues
            .Where(issue => RequiredFields.Contains(issue.Field))
            .Select(issue => issue.Field)
            .Distinct(StringComparer.Ordinal)
            .Count();
        var completedFieldCount = RequiredFields.Count - invalidRequiredFieldCount;
        return completedFieldCount * 100 / RequiredFields.Count;
    }

    public string GetCurrentStep(MortgageApplication application)
    {
        return GetNextUiAction(application) switch
        {
            UiAction.ShowPersonalInfo => "personal-info",
            UiAction.ShowEmployment => "employment",
            UiAction.ShowFinancialInfo => "financial-info",
            UiAction.ShowProperty => "property",
            UiAction.ShowComparison => "comparison",
            UiAction.ShowRecommendation => "recommendation",
            UiAction.ShowReview => "review",
            _ => "offers"
        };
    }

    public UiAction GetNextUiAction(MortgageApplication application)
    {
        var issues = validationService.Validate(application).Issues;
        if (issues.Any(issue => issue.Field.StartsWith("personalInfo.", StringComparison.Ordinal)))
            return UiAction.ShowPersonalInfo;
        if (issues.Any(issue => issue.Field.StartsWith("employmentInfo.", StringComparison.Ordinal)))
            return UiAction.ShowEmployment;
        if (issues.Any(issue => issue.Field.StartsWith("financialInfo.", StringComparison.Ordinal)))
            return UiAction.ShowFinancialInfo;
        if (issues.Any(issue => issue.Field.StartsWith("propertyInfo.", StringComparison.Ordinal)))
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
            GetCurrentStep(application),
            application.Status);
    }
}
