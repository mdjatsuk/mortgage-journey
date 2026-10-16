using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;
using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class MortgageCopilotOrchestratorTests
{
    [Fact]
    public async Task Handle_RoutesAllowListedGuestCapabilityWithScenarioReferenceReadOnly()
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

        var result = await orchestrator.HandleAsync(
            request,
            new CopilotCallerContext(CopilotAudience.Guest),
            CancellationToken.None);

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
    public async Task Handle_RejectsUnregisteredCapabilityWithStructuredError()
    {
        var orchestrator = new MortgageCopilotOrchestrator(
            [],
            CreateScenarioService());

        var result = await orchestrator.HandleAsync(
            new CopilotInteractionRequest
            {
                Capability = "document.extract",
                Message = "Read my documents"
            },
            new CopilotCallerContext(CopilotAudience.Guest),
            CancellationToken.None);

        Assert.Null(result.Response);
        Assert.Equal("COPILOT_CAPABILITY_UNSUPPORTED", result.ErrorCode);
        Assert.Equal(422, result.HttpStatusCode);
    }

    [Fact]
    public async Task Handle_DeniesGuestAccessToApplicationOnlyCapability()
    {
        var capability = new TestCapability("application.progress");
        var orchestrator = new MortgageCopilotOrchestrator(
            [capability],
            CreateScenarioService());

        var result = await orchestrator.HandleAsync(
            new CopilotInteractionRequest
            {
                Capability = "application.progress",
                Message = "What should I do next?"
            },
            new CopilotCallerContext(CopilotAudience.Guest),
            CancellationToken.None);

        Assert.Null(result.Response);
        Assert.Equal("COPILOT_CAPABILITY_FORBIDDEN", result.ErrorCode);
        Assert.Equal(403, result.HttpStatusCode);
        Assert.Null(capability.Context);
    }

    [Fact]
    public async Task Handle_RoutesApplicationCapabilityOnlyWithAuthenticatedContext()
    {
        var scenarioService = CreateScenarioService();
        var applicationId = Guid.NewGuid();
        var capability = new TestCapability("application.progress");
        var orchestrator = new MortgageCopilotOrchestrator([capability], scenarioService);

        var result = await orchestrator.HandleAsync(
            new CopilotInteractionRequest
            {
                Capability = "application.progress",
                Message = "What should I do next?"
            },
            new CopilotCallerContext(
                CopilotAudience.AuthenticatedApplication,
                applicationId),
            CancellationToken.None);

        Assert.NotNull(result.Response);
        Assert.Equal("AuthenticatedApplication", result.Response.Audience);
        Assert.Equal(applicationId, capability.Context!.ApplicationId);
    }

    [Fact]
    public async Task Handle_ReturnsNotFoundForUnknownScenarioWithoutRouting()
    {
        var capability = new TestCapability("knowledge.lookup");
        var orchestrator = new MortgageCopilotOrchestrator(
            [capability],
            CreateScenarioService());

        var result = await orchestrator.HandleAsync(
            new CopilotInteractionRequest
            {
                Capability = "knowledge.lookup",
                Message = "Mortgage",
                ScenarioId = Guid.NewGuid()
            },
            new CopilotCallerContext(CopilotAudience.Guest),
            CancellationToken.None);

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

        public Task<CopilotCapabilityResponse?> ExecuteAsync(
            CopilotInteractionRequest request,
            CopilotCapabilityContext context,
            CancellationToken cancellationToken)
        {
            Request = request;
            Context = context;
            return Task.FromResult<CopilotCapabilityResponse?>(new CopilotCapabilityResponse(
                "Routed response.",
                [new CopilotUiAction("test", "Test action")],
                [],
                null));
        }
    }
}
