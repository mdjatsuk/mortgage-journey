using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

/// <summary>
/// Reuses deterministic application operations across HTTP and future Copilot adapters.
/// AI tool registration should expose only approved operations, not every facade method.
/// </summary>
public interface IApplicationToolService
{
    MortgageApplication CreateApplication();

    MortgageApplication? GetApplicationState(Guid applicationId);

    ApplicationUpdateResult? UpdatePersonalInfo(Guid applicationId, PersonalInfoRequest request);

    ApplicationUpdateResult? UpdateEmployment(Guid applicationId, EmploymentInfoRequest request);

    ApplicationUpdateResult? UpdateFinancialInfo(Guid applicationId, FinancialInfoRequest request);

    ApplicationUpdateResult? UpdateProperty(Guid applicationId, PropertyInfoRequest request);

    ValidationResult? ValidateApplication(Guid applicationId);

    IReadOnlyList<string>? GetMissingFields(Guid applicationId);

    OfferGenerationResult? GenerateOffers(Guid applicationId);

    IReadOnlyList<MortgageOffer>? GetOffers(Guid applicationId);

    RecommendationResult? GetRecommendation(Guid applicationId);

    ScenarioSimulationResult? SimulateScenario(
        Guid applicationId,
        ScenarioSimulationRequest request);

    ApplicationSummaryResponse? GetSummary(Guid applicationId);

    SubmissionResult? SubmitApplication(Guid applicationId);
}
