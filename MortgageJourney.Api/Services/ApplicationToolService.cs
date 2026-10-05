using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed class ApplicationToolService(
    IApplicationService applicationService,
    IOfferService offerService,
    IRecommendationService recommendationService,
    IScenarioSimulationService scenarioSimulationService,
    IApplicationSummaryService summaryService,
    IApplicationProgressService progressService,
    IApplicationSubmissionService submissionService) : IApplicationToolService
{
    public MortgageApplication CreateApplication() =>
        applicationService.CreateApplication();

    public MortgageApplication? GetApplicationState(Guid applicationId) =>
        applicationService.GetApplication(applicationId);

    public MortgageApplication? UpdatePersonalInfo(
        Guid applicationId,
        PersonalInfoRequest request) =>
        applicationService.UpdatePersonalInfo(applicationId, request);

    public ApplicationUpdateResult? UpdateEmployment(
        Guid applicationId,
        EmploymentInfoRequest request) =>
        applicationService.UpdateEmploymentInfo(applicationId, request);

    public ApplicationUpdateResult? UpdateFinancialInfo(
        Guid applicationId,
        FinancialInfoRequest request) =>
        applicationService.UpdateFinancialInfo(applicationId, request);

    public ApplicationUpdateResult? UpdateProperty(
        Guid applicationId,
        PropertyInfoRequest request) =>
        applicationService.UpdatePropertyInfo(applicationId, request);

    public ValidationResult? ValidateApplication(Guid applicationId) =>
        applicationService.Validate(applicationId);

    public IReadOnlyList<string>? GetMissingFields(Guid applicationId) =>
        applicationService.GetMissingFields(applicationId);

    public OfferGenerationResult? GenerateOffers(Guid applicationId) =>
        offerService.GenerateOffers(applicationId);

    public IReadOnlyList<MortgageOffer>? CompareOffers(Guid applicationId) =>
        offerService.GetOffers(applicationId);

    public RecommendationResult? GetRecommendation(Guid applicationId) =>
        recommendationService.GetRecommendation(applicationId);

    public ScenarioSimulationResult? SimulateScenario(
        Guid applicationId,
        ScenarioSimulationRequest request) =>
        scenarioSimulationService.Simulate(applicationId, request);

    public ApplicationSummaryResponse? GetSummary(Guid applicationId) =>
        summaryService.GetSummary(applicationId);

    public ApplicationProgress? GetProgress(Guid applicationId)
    {
        var application = applicationService.GetApplication(applicationId);
        return application is null ? null : progressService.GetProgress(application);
    }

    public UiAction? GetNextUiAction(Guid applicationId)
    {
        var application = applicationService.GetApplication(applicationId);
        return application is null ? null : progressService.GetNextUiAction(application);
    }

    public SubmissionResult? SubmitApplication(Guid applicationId) =>
        submissionService.Submit(applicationId);
}
