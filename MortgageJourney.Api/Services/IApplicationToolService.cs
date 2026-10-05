using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public interface IApplicationToolService
{
    MortgageApplication CreateApplication();

    MortgageApplication? GetApplicationState(Guid applicationId);

    MortgageApplication? UpdatePersonalInfo(Guid applicationId, PersonalInfoRequest request);

    ApplicationUpdateResult? UpdateEmployment(Guid applicationId, EmploymentInfoRequest request);

    ApplicationUpdateResult? UpdateFinancialInfo(Guid applicationId, FinancialInfoRequest request);

    ApplicationUpdateResult? UpdateProperty(Guid applicationId, PropertyInfoRequest request);

    ValidationResult? ValidateApplication(Guid applicationId);

    IReadOnlyList<string>? GetMissingFields(Guid applicationId);

    OfferGenerationResult? GenerateOffers(Guid applicationId);

    IReadOnlyList<MortgageOffer>? CompareOffers(Guid applicationId);

    RecommendationResult? GetRecommendation(Guid applicationId);

    ScenarioSimulationResult? SimulateScenario(
        Guid applicationId,
        ScenarioSimulationRequest request);

    ApplicationSummaryResponse? GetSummary(Guid applicationId);

    ApplicationProgress? GetProgress(Guid applicationId);

    UiAction? GetNextUiAction(Guid applicationId);

    SubmissionResult? SubmitApplication(Guid applicationId);
}
