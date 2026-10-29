using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

/// <summary>
/// Reuses deterministic application operations across HTTP and future Copilot adapters.
/// AI tool registration should expose only approved operations, not every facade method.
/// </summary>
public interface IApplicationToolService
{
    MortgageApplication CreateApplication(string ownerUserId);

    MortgageApplication? GetApplicationState(Guid applicationId, string ownerUserId);

    ApplicationUpdateResult? UpdatePersonalInfo(
        Guid applicationId,
        string ownerUserId,
        PersonalInfoRequest request);

    ApplicationUpdateResult? UpdateEmployment(
        Guid applicationId,
        string ownerUserId,
        EmploymentInfoRequest request);

    ApplicationUpdateResult? UpdateFinancialInfo(
        Guid applicationId,
        string ownerUserId,
        FinancialInfoRequest request);

    ApplicationUpdateResult? UpdateProperty(
        Guid applicationId,
        string ownerUserId,
        PropertyInfoRequest request);

    ApplicationUpdateResult? SelectOffer(Guid applicationId, string ownerUserId, Guid offerId);

    ValidationResult? ValidateApplication(Guid applicationId, string ownerUserId);

    IReadOnlyList<string>? GetMissingFields(Guid applicationId, string ownerUserId);

    OfferGenerationResult? GenerateOffers(Guid applicationId, string ownerUserId);

    IReadOnlyList<MortgageOffer>? GetOffers(Guid applicationId, string ownerUserId);

    RecommendationResult? GetRecommendation(Guid applicationId, string ownerUserId);

    ScenarioSimulationResult? SimulateScenario(
        Guid applicationId,
        string ownerUserId,
        ScenarioSimulationRequest request);

    ApplicationSummaryResponse? GetSummary(Guid applicationId, string ownerUserId);

    SubmissionResult? SubmitApplication(
        Guid applicationId,
        string ownerUserId,
        SubmitApplicationRequest request);

    bool IsOwnedBy(Guid applicationId, string ownerUserId);
}
