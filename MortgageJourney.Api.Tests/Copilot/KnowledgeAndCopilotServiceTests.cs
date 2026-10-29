using MortgageJourney.Api.Models;
using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class KnowledgeAndCopilotServiceTests
{
    [Theory]
    [InlineData("mortgage")]
    [InlineData("down payment")]
    [InlineData("interest rate")]
    [InlineData("required documents")]
    [InlineData("why information is requested")]
    public void StaticKnowledgeService_ReturnsKnownTopics(string topic)
    {
        var article = new StaticKnowledgeService().GetTopic(topic);

        Assert.NotNull(article);
        Assert.NotEmpty(article.Title);
        Assert.NotEmpty(article.Explanation);
    }

    [Fact]
    public void StaticKnowledgeService_ReturnsNullForUnknownTopic()
    {
        Assert.Null(new StaticKnowledgeService().GetTopic("unrecognized topic"));
    }

    [Fact]
    public void PlaceholderCopilotService_ReturnsDeterministicGuidanceWithoutExternalConfiguration()
    {
        var (application, toolService) = CreateToolService();
        var copilotService = new PlaceholderCopilotService(
            toolService,
            new ApplicationProgressService(new ValidationService()));

        var response = copilotService.GetResponse(application.Id, "test-user");

        Assert.NotNull(response);
        Assert.Equal(UiAction.ShowPersonalInfo, response.UiAction);
        Assert.Contains("missing application field", response.Message);
        Assert.Contains("personalInfo.firstName", response.MissingFields);
        Assert.Equal(0, response.Progress.CompletionPercentage);
        Assert.Null(copilotService.GetResponse(Guid.NewGuid(), "test-user"));
    }

    private static (MortgageApplication Application, ApplicationToolService ToolService)
        CreateToolService()
    {
        var store = new ApplicationStore();
        var validationService = new ValidationService();
        var calculationService = new MortgageCalculationService();
        var settings = new BankAdapters.MockOfferSettings { ReferenceRate = 3.5m };
        BankAdapters.IBankAdapter[] adapters =
        [
            new BankAdapters.BankAAdapter(calculationService, settings),
            new BankAdapters.BankBAdapter(calculationService, settings),
            new BankAdapters.BankCAdapter(calculationService, settings)
        ];

        var applicationService = new ApplicationService(store, validationService);
        var offerService = new OfferService(store, validationService, adapters);
        var toolService = new ApplicationToolService(
            applicationService,
            offerService,
            new RecommendationService(store),
            new ScenarioSimulationService(store, validationService, adapters),
            new ApplicationSummaryService(store, new ApplicationProgressService(validationService)),
            new ApplicationSubmissionService(store, validationService));

        return (applicationService.CreateApplication("test-user"), toolService);
    }
}
