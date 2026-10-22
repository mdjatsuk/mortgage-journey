using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;
using MortgageJourney.Api.Services;
using Microsoft.AspNetCore.Http;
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
        var orchestrator = CreateOrchestrator([capability], scenarioService);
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
            CreateScenarioService(),
            CreateApplicationToolService());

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
            CreateScenarioService(),
            CreateApplicationToolService());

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
        const string userId = "test-user";
        var applicationTools = CreateApplicationToolService();
        var application = applicationTools.CreateApplication(userId);
        var applicationId = application.Id;
        var capability = new TestCapability("application.progress");
        var orchestrator = CreateOrchestrator(
            [capability],
            scenarioService,
            applicationTools);

        var result = await orchestrator.HandleAsync(
            new CopilotInteractionRequest
            {
                Capability = "application.progress",
                Message = "What should I do next?"
            },
            new CopilotCallerContext(
                CopilotAudience.AuthenticatedApplication,
                userId,
                applicationId),
            CancellationToken.None);

        Assert.NotNull(result.Response);
        Assert.Equal("AuthenticatedApplication", result.Response.Audience);
        Assert.Equal(applicationId, capability.Context!.ApplicationId);
    }

    [Fact]
    public async Task Handle_AllowsAuthenticatedGeneralCapabilityWithoutApplicationContext()
    {
        var scenarioService = CreateScenarioService();
        var capability = new TestCapability("knowledge.lookup");
        var orchestrator = CreateOrchestrator([capability], scenarioService);

        var result = await orchestrator.HandleAsync(
            new CopilotInteractionRequest
            {
                Capability = "knowledge.lookup",
                Message = "Explain interest rates."
            },
            new CopilotCallerContext(
                CopilotAudience.AuthenticatedApplication,
                "test-user"),
            CancellationToken.None);

        Assert.NotNull(result.Response);
        Assert.Equal("AuthenticatedApplication", result.Response.Audience);
        Assert.Null(capability.Context!.ApplicationId);
    }

    [Fact]
    public async Task Handle_AllowsAuthenticatedMortgageGuidanceWithoutApplicationContext()
    {
        var capability = new TestCapability("mortgage.guidance");
        var orchestrator = CreateOrchestrator([capability], CreateScenarioService());

        var result = await orchestrator.HandleAsync(
            new CopilotInteractionRequest
            {
                Capability = "mortgage.guidance",
                Message = "Explain loan-to-value."
            },
            new CopilotCallerContext(
                CopilotAudience.AuthenticatedApplication,
                "test-user"),
            CancellationToken.None);

        Assert.NotNull(result.Response);
        Assert.Equal("mortgage.guidance", result.Response.Capability);
        Assert.Null(capability.Context!.ApplicationId);
    }

    [Fact]
    public async Task Handle_RejectsUnauthenticatedApplicationContextBeforeRouting()
    {
        var capability = new TestCapability("mortgage.guidance");
        var orchestrator = CreateOrchestrator([capability], CreateScenarioService());
        var result = await orchestrator.HandleAsync(
            new CopilotInteractionRequest
            {
                Capability = "mortgage.guidance",
                Message = "Explain my application.",
                ApplicationId = Guid.NewGuid()
            },
            new CopilotCallerContext(CopilotAudience.Guest),
            CancellationToken.None);

        Assert.Equal("APPLICATION_AUTHENTICATION_REQUIRED", result.ErrorCode);
        Assert.Equal(StatusCodes.Status401Unauthorized, result.HttpStatusCode);
        Assert.Null(capability.Context);
    }

    [Fact]
    public async Task Handle_HidesForeignApplicationAndRejectsAmbiguousContextBeforeRouting()
    {
        const string owner = "test-user-a";
        var applications = CreateApplicationToolService();
        var application = applications.CreateApplication(owner);
        var capability = new TestCapability("mortgage.guidance");
        var orchestrator = CreateOrchestrator(
            [capability],
            CreateScenarioService(),
            applications);
        var caller = new CopilotCallerContext(
            CopilotAudience.AuthenticatedApplication,
            "test-user-b");

        var foreign = await orchestrator.HandleAsync(
            new CopilotInteractionRequest
            {
                Capability = "mortgage.guidance",
                Message = "Explain my application.",
                ApplicationId = application.Id
            },
            caller,
            CancellationToken.None);
        Assert.Equal("APPLICATION_NOT_FOUND", foreign.ErrorCode);
        Assert.Equal(StatusCodes.Status404NotFound, foreign.HttpStatusCode);
        Assert.Null(capability.Context);

        var ambiguous = await orchestrator.HandleAsync(
            new CopilotInteractionRequest
            {
                Capability = "mortgage.guidance",
                Message = "Explain my application and scenario.",
                ApplicationId = application.Id,
                ScenarioId = Guid.NewGuid()
            },
            caller with { UserId = owner },
            CancellationToken.None);
        Assert.Equal("COPILOT_CONTEXT_AMBIGUOUS", ambiguous.ErrorCode);
        Assert.Equal(StatusCodes.Status400BadRequest, ambiguous.HttpStatusCode);
        Assert.Null(capability.Context);
    }

    [Fact]
    public async Task Handle_RejectsApplicationProgressWithoutOwnedApplicationContext()
    {
        var capability = new TestCapability("application.progress");
        var orchestrator = CreateOrchestrator([capability], CreateScenarioService());

        var result = await orchestrator.HandleAsync(
            new CopilotInteractionRequest
            {
                Capability = "application.progress",
                Message = "Show my progress."
            },
            new CopilotCallerContext(
                CopilotAudience.AuthenticatedApplication,
                "test-user",
                Guid.NewGuid()),
            CancellationToken.None);

        Assert.Equal("APPLICATION_CONTEXT_REQUIRED", result.ErrorCode);
        Assert.Equal(StatusCodes.Status403Forbidden, result.HttpStatusCode);
        Assert.Null(capability.Context);
    }

    [Fact]
    public async Task Handle_ReturnsNotFoundForUnknownScenarioWithoutRouting()
    {
        var capability = new TestCapability("knowledge.lookup");
        var orchestrator = new MortgageCopilotOrchestrator(
            [capability],
            CreateScenarioService(),
            CreateApplicationToolService());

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

    private static MortgageCopilotOrchestrator CreateOrchestrator(
        IEnumerable<ICopilotCapability> capabilities,
        IMortgageScenarioService scenarioService,
        IApplicationToolService? applicationToolService = null) =>
        new(
            capabilities,
            scenarioService,
            applicationToolService ?? CreateApplicationToolService());

    private static ApplicationToolService CreateApplicationToolService()
    {
        var store = new ApplicationStore();
        var validation = new ValidationService();
        var calculation = new MortgageCalculationService();
        var settings = new BankAdapters.MockOfferSettings();
        BankAdapters.IBankAdapter[] adapters =
        [
            new BankAdapters.BankAAdapter(calculation, settings),
            new BankAdapters.BankBAdapter(calculation, settings),
            new BankAdapters.BankCAdapter(calculation, settings)
        ];
        return new ApplicationToolService(
            new ApplicationService(store, validation),
            new OfferService(store, validation, adapters),
            new RecommendationService(store),
            new ScenarioSimulationService(store, validation, adapters),
            new ApplicationSummaryService(store, new ApplicationProgressService(validation)),
            new ApplicationSubmissionService(store, validation));
    }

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
