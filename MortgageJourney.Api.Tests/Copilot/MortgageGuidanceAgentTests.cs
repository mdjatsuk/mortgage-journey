using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MortgageJourney.Api.BankAdapters;
using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;
using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class MortgageGuidanceAgentTests
{
    [Fact]
    public async Task Answer_UsesReadOnlyScenarioToolsAndGroundsResponseInServiceResults()
    {
        var scenarioService = CreateScenarioService();
        var scenario = scenarioService.CreateScenario(ValidScenario()).Scenario!;
        var generated = scenarioService.GenerateOffers(scenario.Id)!;
        var original = scenarioService.GetScenario(scenario.Id)!;
        var originalOfferIds = original.Offers.Select(offer => offer.Id).ToArray();
        var firstCallId = Guid.NewGuid().ToString();
        var secondCallId = Guid.NewGuid().ToString();
        var thirdCallId = Guid.NewGuid().ToString();
        var model = new FakeModelClient(
            new MortgageGuidanceModelResponse(
                null,
                [
                    new(firstCallId, "get_mortgage_scenario", "{}"),
                    new(secondCallId, "get_scenario_offers", "{}"),
                    new(thirdCallId, "get_affordability_assessments", "{}")
                ]),
            new MortgageGuidanceModelResponse(
                "Your affordability and indicative offers are summarized here.",
                []));
        var agent = CreateAgent(
            model,
            new MortgageGuidanceToolExecutor(scenarioService, new StaticKnowledgeService()));

        var result = await agent.AnswerAsync(
            "Explain my affordability assessment and offers.",
            "en",
            scenario.Id,
            CancellationToken.None);

        Assert.Null(result.ErrorCode);
        Assert.Equal(
            "Your affordability and indicative offers are summarized here.",
            result.Message);
        Assert.Equal(
            [
                "search_mortgage_knowledge",
                "get_mortgage_scenario",
                "get_scenario_offers",
                "get_affordability_assessments"
            ],
            model.Calls[0].Tools.Select(tool => tool.Name));
        Assert.Contains("After an answer, explain briefly what it means", model.Calls[0].Instructions);
        Assert.Contains("why you ask", model.Calls[0].Instructions);
        Assert.Contains("four short sentences maximum", model.Calls[0].Instructions);

        var followUpInput = model.Calls[1].Input;
        var offersJson = JsonDocument.Parse(
            OutputFor(followUpInput, secondCallId));
        var assessmentsJson = JsonDocument.Parse(
            OutputFor(followUpInput, thirdCallId));
        using (offersJson)
        using (assessmentsJson)
        {
            var returnedOfferIds = offersJson.RootElement.EnumerateArray()
                .Select(offer => offer.GetProperty("id").GetGuid())
                .ToArray();
            var returnedAssessmentIds = assessmentsJson.RootElement.EnumerateArray()
                .Select(assessment => assessment.GetProperty("id").GetGuid())
                .ToArray();
            Assert.Equal(generated.Offers.Select(offer => offer.Id), returnedOfferIds);
            Assert.Equal(returnedOfferIds, returnedAssessmentIds);
            Assert.All(
                assessmentsJson.RootElement.EnumerateArray(),
                assessment =>
                {
                    Assert.False(string.IsNullOrWhiteSpace(
                        assessment.GetProperty("bankName").GetString()));
                    Assert.True(assessment.TryGetProperty("assessment", out _));
                });
        }

        var unchanged = scenarioService.GetScenario(scenario.Id)!;
        Assert.Equal(original.PropertyPrice, unchanged.PropertyPrice);
        Assert.Equal(original.DownPayment, unchanged.DownPayment);
        Assert.Equal(original.LoanPeriodYears, unchanged.LoanPeriodYears);
        Assert.Equal(originalOfferIds, unchanged.Offers.Select(offer => offer.Id));
    }

    [Fact]
    public async Task Answer_RestrictsGuestWithoutScenarioToKnowledgeAndRejectsScenarioToolCall()
    {
        var callId = Guid.NewGuid().ToString();
        var model = new FakeModelClient(
            new MortgageGuidanceModelResponse(
                null,
                [new(callId, "get_mortgage_scenario", "{}")]));
        var executor = new RecordingToolExecutor();
        var agent = CreateAgent(model, executor);

        var result = await agent.AnswerAsync(
            "What is my mortgage scenario?",
            null,
            null,
            CancellationToken.None);

        Assert.Equal("COPILOT_INVALID_TOOL_CALL", result.ErrorCode);
        Assert.Equal(["search_mortgage_knowledge"], model.Calls[0].Tools.Select(tool => tool.Name));
        Assert.Null(executor.LastScenarioId);
        Assert.Equal("get_mortgage_scenario", executor.LastToolName);
    }

    [Fact]
    public async Task Answer_DeclinesWhatIfWithoutCallingModelOrChangingScenario()
    {
        var model = new FakeModelClient();
        var executor = new RecordingToolExecutor();
        var agent = CreateAgent(model, executor);

        var result = await agent.AnswerAsync(
            "What happens if I increase my down payment to 60000 euros?",
            null,
            Guid.NewGuid(),
            CancellationToken.None);

        Assert.Contains("have not changed your scenario", result.Message);
        Assert.Empty(model.Calls);
        Assert.Null(executor.LastToolName);
    }

    [Fact]
    public async Task Answer_ApplicationQuestionsDoNotGetBlockedByEarlyWhatIfDetection()
    {
        var model = new FakeModelClient(new MortgageGuidanceModelResponse(
            "The saved document analysis reports an identity mismatch.",
            []));
        var executor = new RecordingToolExecutor();
        var agent = CreateAgent(model, executor);

        var result = await agent.AnswerAsync(
            "What if my application documents contain a mismatch?",
            "en",
            null,
            CancellationToken.None,
            Guid.NewGuid(),
            "test-user");

        Assert.Null(result.ErrorCode);
        Assert.Single(model.Calls);
        Assert.Contains(
            "get_application_document_analyses",
            model.Calls[0].Tools.Select(tool => tool.Name));
    }

    [Fact]
    public async Task Answer_ConvertsProviderErrorsIntoSafeStructuredResults()
    {
        var model = new ThrowingModelClient(new MortgageGuidanceProviderException(
            "COPILOT_PROVIDER_UNAVAILABLE",
            "Safe provider error.",
            StatusCodes.Status503ServiceUnavailable));
        var agent = CreateAgent(model, new RecordingToolExecutor());

        var result = await agent.AnswerAsync(
            "Explain Euribor.",
            null,
            null,
            CancellationToken.None);

        Assert.Equal("COPILOT_PROVIDER_UNAVAILABLE", result.ErrorCode);
        Assert.Equal("Safe provider error.", result.ErrorMessage);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, result.HttpStatusCode);
    }

    [Fact]
    public async Task Answer_ReportsTimeoutFromModelClient()
    {
        var model = new BlockingModelClient();
        var agent = new MortgageGuidanceAgent(
            model,
            new RecordingToolExecutor(),
            Options.Create(new MortgageGuidanceOptions { RequestTimeoutSeconds = 1 }));

        var result = await agent.AnswerAsync(
            "Explain Euribor.",
            null,
            null,
            CancellationToken.None);

        Assert.Equal("COPILOT_PROVIDER_TIMEOUT", result.ErrorCode);
        Assert.Equal(StatusCodes.Status504GatewayTimeout, result.HttpStatusCode);
    }

    [Fact]
    public async Task Answer_MapsIncompleteEmptyResponseToRetryableProviderFailure()
    {
        var model = new FakeModelClient(
            new MortgageGuidanceModelResponse(
                null,
                [],
                "Incomplete",
                "max_output_tokens"));
        var agent = CreateAgent(model, new RecordingToolExecutor());

        var result = await agent.AnswerAsync(
            "Explain Euribor.",
            null,
            null,
            CancellationToken.None);

        Assert.Equal("COPILOT_PROVIDER_INCOMPLETE", result.ErrorCode);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, result.HttpStatusCode);
        Assert.Null(result.Message);
    }

    [Fact]
    public async Task OpenAiClient_ReportsMissingConfigurationWithoutMakingRequest()
    {
        var client = new OpenAIResponsesGuidanceClient(
            Options.Create(new MortgageGuidanceOptions()),
            NullLogger<OpenAIResponsesGuidanceClient>.Instance);

        var exception = await Assert.ThrowsAsync<MortgageGuidanceProviderException>(() =>
            client.CreateResponseAsync(
                "instructions",
                [new MortgageGuidanceInputItem("user", "Explain Euribor.")],
                [],
                CancellationToken.None));

        Assert.Equal("COPILOT_PROVIDER_NOT_CONFIGURED", exception.ErrorCode);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, exception.HttpStatusCode);
    }

    [Fact]
    public async Task Orchestrator_RoutesGuestGuidanceAndRejectsUnknownScenarioBeforeCallingAgent()
    {
        var scenarioService = CreateScenarioService();
        var agent = new RecordingAgent();
        var capability = new MortgageGuidanceCopilotCapability(agent);
        var orchestrator = new MortgageCopilotOrchestrator(
            [capability],
            scenarioService,
            CreateApplicationToolService());
        var scenario = scenarioService.CreateScenario(ValidScenario()).Scenario!;

        var success = await orchestrator.HandleAsync(
            new CopilotInteractionRequest
            {
                Capability = "mortgage.guidance",
                Message = "Explain my indicative offers.",
                Language = "et",
                ScenarioId = scenario.Id
            },
            new CopilotCallerContext(CopilotAudience.Guest),
            CancellationToken.None);

        Assert.NotNull(success.Response);
        Assert.Equal("mortgage.guidance", success.Response.Capability);
        Assert.Equal("Guest", success.Response.Audience);
        Assert.Equal("Agent response.", success.Response.Message);
        Assert.Equal(scenario.Id, agent.LastScenarioId);
        Assert.Equal("et", agent.LastLanguage);

        var missing = await orchestrator.HandleAsync(
            new CopilotInteractionRequest
            {
                Capability = "mortgage.guidance",
                Message = "Explain my scenario.",
                ScenarioId = Guid.NewGuid()
            },
            new CopilotCallerContext(CopilotAudience.Guest),
            CancellationToken.None);

        Assert.Equal("SCENARIO_NOT_FOUND", missing.ErrorCode);
        Assert.Equal(1, agent.CallCount);
    }

    private static MortgageGuidanceAgent CreateAgent(
        IMortgageGuidanceModelClient model,
        IMortgageGuidanceToolExecutor executor) =>
        new(
            model,
            executor,
            Options.Create(new MortgageGuidanceOptions { RequestTimeoutSeconds = 5 }));

    private static string OutputFor(
        IReadOnlyList<MortgageGuidanceInputItem> input,
        string callId) =>
        input.Single(item => item.Kind == "function_output" && item.CallId == callId).Content;

    private static MortgageScenarioService CreateScenarioService()
    {
        var calculationService = new MortgageCalculationService();
        var settings = new MockOfferSettings { ReferenceRate = 3.5m };
        IBankAdapter[] adapters =
        [
            new BankAAdapter(calculationService, settings),
            new BankBAdapter(calculationService, settings),
            new BankCAdapter(calculationService, settings)
        ];
        return new MortgageScenarioService(
            new MortgageScenarioStore(),
            new ScenarioValidationService(),
            adapters,
            new MortgageAffordabilityService(
                calculationService,
                new ScenarioValidationService()));
    }

    private static ApplicationToolService CreateApplicationToolService()
    {
        var store = new ApplicationStore();
        var validation = new ValidationService();
        var calculation = new MortgageCalculationService();
        var settings = new MockOfferSettings();
        IBankAdapter[] adapters =
        [
            new BankAAdapter(calculation, settings),
            new BankBAdapter(calculation, settings),
            new BankCAdapter(calculation, settings)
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

    private sealed class FakeModelClient(
        params MortgageGuidanceModelResponse[] responses) : IMortgageGuidanceModelClient
    {
        private readonly Queue<MortgageGuidanceModelResponse> _responses = new(responses);

        public List<ModelCall> Calls { get; } = [];

        public Task<MortgageGuidanceModelResponse> CreateResponseAsync(
            string instructions,
            IReadOnlyList<MortgageGuidanceInputItem> input,
            IReadOnlyList<MortgageGuidanceToolDefinition> tools,
            CancellationToken cancellationToken)
        {
            Calls.Add(new ModelCall(instructions, input.ToArray(), tools.ToArray()));
            return Task.FromResult(_responses.Dequeue());
        }
    }

    private sealed record ModelCall(
        string Instructions,
        IReadOnlyList<MortgageGuidanceInputItem> Input,
        IReadOnlyList<MortgageGuidanceToolDefinition> Tools);

    private sealed class RecordingToolExecutor : IMortgageGuidanceToolExecutor
    {
        public string? LastToolName { get; private set; }

        public Guid? LastScenarioId { get; private set; }
        public Guid? LastApplicationId { get; private set; }
        public string? LastUserId { get; private set; }

        public Task<string> ExecuteAsync(
            string toolName,
            string arguments,
            Guid? scenarioId,
            Guid? applicationId,
            string? userId,
            CancellationToken cancellationToken)
        {
            LastToolName = toolName;
            LastScenarioId = scenarioId;
            LastApplicationId = applicationId;
            LastUserId = userId;
            throw new InvalidMortgageGuidanceToolCallException();
        }
    }

    private sealed class ThrowingModelClient(Exception exception) : IMortgageGuidanceModelClient
    {
        public Task<MortgageGuidanceModelResponse> CreateResponseAsync(
            string instructions,
            IReadOnlyList<MortgageGuidanceInputItem> input,
            IReadOnlyList<MortgageGuidanceToolDefinition> tools,
            CancellationToken cancellationToken) =>
            Task.FromException<MortgageGuidanceModelResponse>(exception);
    }

    private sealed class BlockingModelClient : IMortgageGuidanceModelClient
    {
        public async Task<MortgageGuidanceModelResponse> CreateResponseAsync(
            string instructions,
            IReadOnlyList<MortgageGuidanceInputItem> input,
            IReadOnlyList<MortgageGuidanceToolDefinition> tools,
            CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("Unreachable");
        }
    }

    private sealed class RecordingAgent : IMortgageGuidanceAgent
    {
        public int CallCount { get; private set; }

        public string? LastLanguage { get; private set; }

        public Guid? LastScenarioId { get; private set; }
        public Guid? LastApplicationId { get; private set; }
        public string? LastUserId { get; private set; }

        public Task<MortgageGuidanceResult> AnswerAsync(
            string question,
            string? language,
            Guid? scenarioId,
            CancellationToken cancellationToken,
            Guid? applicationId = null,
            string? userId = null)
        {
            CallCount++;
            LastLanguage = language;
            LastScenarioId = scenarioId;
            LastApplicationId = applicationId;
            LastUserId = userId;
            return Task.FromResult(new MortgageGuidanceResult("Agent response."));
        }
    }
}
