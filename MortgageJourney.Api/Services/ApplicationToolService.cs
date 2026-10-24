using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed class ApplicationToolService(
    IApplicationService applicationService,
    IOfferService offerService,
    IRecommendationService recommendationService,
    IScenarioSimulationService scenarioSimulationService,
    IApplicationSummaryService summaryService,
    IApplicationSubmissionService submissionService) : IApplicationToolService
{
    public MortgageApplication CreateApplication(string ownerUserId) =>
        applicationService.CreateApplication(ownerUserId);

    public MortgageApplication? GetApplicationState(Guid applicationId, string ownerUserId) =>
        IsOwnedBy(applicationId, ownerUserId)
            ? applicationService.GetApplication(applicationId)
            : null;

    public ApplicationUpdateResult? UpdatePersonalInfo(
        Guid applicationId,
        string ownerUserId,
        PersonalInfoRequest request) =>
        IsOwnedBy(applicationId, ownerUserId)
            ? applicationService.UpdatePersonalInfo(applicationId, request)
            : null;

    public ApplicationUpdateResult? UpdateEmployment(
        Guid applicationId,
        string ownerUserId,
        EmploymentInfoRequest request) =>
        IsOwnedBy(applicationId, ownerUserId)
            ? applicationService.UpdateEmploymentInfo(applicationId, request)
            : null;

    public ApplicationUpdateResult? UpdateFinancialInfo(
        Guid applicationId,
        string ownerUserId,
        FinancialInfoRequest request) =>
        IsOwnedBy(applicationId, ownerUserId)
            ? applicationService.UpdateFinancialInfo(applicationId, request)
            : null;

    public ApplicationUpdateResult? UpdateProperty(
        Guid applicationId,
        string ownerUserId,
        PropertyInfoRequest request) =>
        IsOwnedBy(applicationId, ownerUserId)
            ? applicationService.UpdatePropertyInfo(applicationId, request)
            : null;

    public ApplicationUpdateResult? SelectOffer(
        Guid applicationId,
        string ownerUserId,
        Guid offerId) =>
        IsOwnedBy(applicationId, ownerUserId)
            ? applicationService.SelectOffer(applicationId, offerId)
            : null;

    public ValidationResult? ValidateApplication(Guid applicationId, string ownerUserId) =>
        IsOwnedBy(applicationId, ownerUserId)
            ? applicationService.Validate(applicationId)
            : null;

    public IReadOnlyList<string>? GetMissingFields(Guid applicationId, string ownerUserId) =>
        IsOwnedBy(applicationId, ownerUserId)
            ? applicationService.GetMissingFields(applicationId)
            : null;

    public OfferGenerationResult? GenerateOffers(Guid applicationId, string ownerUserId) =>
        IsOwnedBy(applicationId, ownerUserId)
            ? offerService.GenerateOffers(applicationId)
            : null;

    public IReadOnlyList<MortgageOffer>? GetOffers(Guid applicationId, string ownerUserId) =>
        IsOwnedBy(applicationId, ownerUserId)
            ? offerService.GetOffers(applicationId)
            : null;

    public RecommendationResult? GetRecommendation(Guid applicationId, string ownerUserId) =>
        IsOwnedBy(applicationId, ownerUserId)
            ? recommendationService.GetRecommendation(applicationId)
            : null;

    public ScenarioSimulationResult? SimulateScenario(
        Guid applicationId,
        string ownerUserId,
        ScenarioSimulationRequest request) =>
        IsOwnedBy(applicationId, ownerUserId)
            ? scenarioSimulationService.Simulate(applicationId, request)
            : null;

    public ApplicationSummaryResponse? GetSummary(Guid applicationId, string ownerUserId) =>
        IsOwnedBy(applicationId, ownerUserId)
            ? summaryService.GetSummary(applicationId)
            : null;

    public SubmissionResult? SubmitApplication(
        Guid applicationId,
        string ownerUserId,
        SubmitApplicationRequest request) =>
        IsOwnedBy(applicationId, ownerUserId)
            ? submissionService.Submit(applicationId, request)
            : null;

    public bool IsOwnedBy(Guid applicationId, string ownerUserId) =>
        !string.IsNullOrWhiteSpace(ownerUserId) &&
        string.Equals(
            applicationService.GetApplication(applicationId)?.OwnerUserId,
            ownerUserId,
            StringComparison.Ordinal);
}
