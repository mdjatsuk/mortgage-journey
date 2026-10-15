using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;
using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class MortgageCopilotOrchestratorTests
{
    [Fact]
    public void Handle_RoutesAllowListedGuestCapabilityWithScenarioReferenceReadOnly()
    {
        var scenarioService = CreateScenarioService();
        var scenario = scenarioService.CreateScenario(ValidScenario()).Scenario!;
        var capability = new TestCapability("knowledge.lookup");
        var orchestrator = new MortgageCopilotOrchestrator([capability], scenarioService);
        var request = new CopilotInteractionRequest
        {
            Capability = "knowledge.lookup",
            Message = "Explain mortgage interest",
            ScenarioId = scenario.Id
        };

        var result = orchestrator.Handle(
            request,
            new CopilotCallerContext(CopilotAudience.Guest));

        Assert.NotNull(result.Response);
        Assert.Equal("knowledge.lookup", result.Response.Capability);
        Assert.Equal("Guest", result.Response.Audience);
        Assert.Equal("Routed response.", result.Response.Message);
        Assert.Equal(scenario.Id, capability.Context!.ScenarioId);
        Assert.Equal(request.Message, capability.Request!.Message);
        Assert.Equal(250000m, scenarioService.GetScenario(scenario.Id)!.PropertyPrice);
        Assert.Equal(50000m, scenarioService.GetScenario(scenario.Id)!.DownPayment);
    }

    [Fact]
    public void Handle_RejectsUnregisteredCapabilityWithStructuredError()
    {
        var orchestrator = new MortgageCopilotOrchestrator(
            [],
            CreateScenarioService());

        var result = orchestrator.Handle(
            new CopilotInteractionRequest
            {
                Capability = "document.extract",
                Message = "Read my documents"
            },
            new CopilotCallerContext(CopilotAudience.Guest));

        Assert.Null(result.Response);
        Assert.Equal("COPILOT_CAPABILITY_UNSUPPORTED", result.ErrorCode);
        Assert.Equal(422, result.HttpStatusCode);
    }

    [Fact]
    public void Handle_DeniesGuestAccessToApplicationOnlyCapability()
    {
        var capability = new TestCapability("application.progress");
        var orchestrator = new MortgageCopilotOrchestrator(
            [capability],
            CreateScenarioService());

        var result = orchestrator.Handle(
            new CopilotInteractionRequest
            {
                Capability = "application.progress",
                Message = "What should I do next?"
            },
            new CopilotCallerContext(CopilotAudience.Guest));

        Assert.Null(result.Response);
        Assert.Equal("COPILOT_CAPABILITY_FORBIDDEN", result.ErrorCode);
        Assert.Equal(403, result.HttpStatusCode);
        Assert.Null(capability.Context);
    }

    [Fact]
    public void Handle_RoutesApplicationCapabilityOnlyWithAuthenticatedContext()
    {
        var scenarioService = CreateScenarioService();
        var applicationId = Guid.NewGuid();
        var capability = new TestCapability("application.progress");
        var orchestrator = new MortgageCopilotOrchestrator([capability], scenarioService);

        var result = orchestrator.Handle(
            new CopilotInteractionRequest
            {
                Capability = "application.progress",
                Message = "What should I do next?"
            },
            new CopilotCallerContext(
                CopilotAudience.AuthenticatedApplication,
                applicationId));

        Assert.NotNull(result.Response);
        Assert.Equal("AuthenticatedApplication", result.Response.Audience);
        Assert.Equal(applicationId, capability.Context!.ApplicationId);
    }

    [Fact]
    public void Handle_ReturnsNotFoundForUnknownScenarioWithoutRouting()
    {
        var capability = new TestCapability("knowledge.lookup");
        var orchestrator = new MortgageCopilotOrchestrator(
            [capability],
            CreateScenarioService());

        var result = orchestrator.Handle(
            new CopilotInteractionRequest
            {
                Capability = "knowledge.lookup",
                Message = "Mortgage",
                ScenarioId = Guid.NewGuid()
            },
            new CopilotCallerContext(CopilotAudience.Guest));

        Assert.Null(result.Response);
        Assert.Equal("SCENARIO_NOT_FOUND", result.ErrorCode);
        Assert.Null(capability.Context);
    }

    private static MortgageScenarioService CreateScenarioService() =>
        new(
            new MortgageScenarioStore(),
            new ScenarioValidationService(),
            [],
            new MortgageAffordabilityService(
                new MortgageCalculationService(),
                new ScenarioValidationService()));

    private static MortgageScenarioRequest ValidScenario() =>
        new()
        {
            PropertyPrice = 250000m,
            DownPayment = 50000m,
            LoanPeriodYears = 25,
            MonthlyNetIncome = 3500m,
            ExistingLoanPayments = 200m,
            OtherMonthlyIncome = 0m
        };

    private sealed class TestCapability(string name) : ICopilotCapability
    {
        public string Name => name;

        public CopilotInteractionRequest? Request { get; private set; }

        public CopilotCapabilityContext? Context { get; private set; }

        public CopilotCapabilityResponse Execute(
            CopilotInteractionRequest request,
            CopilotCapabilityContext context)
        {
            Request = request;
            Context = context;
            return new CopilotCapabilityResponse(
                "Routed response.",
                [new CopilotUiAction("test", "Test action")],
                [],
                null);
        }
    }
}
