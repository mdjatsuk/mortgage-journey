using MortgageJourney.Api.BankAdapters;
using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;
using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class ApplicationToolServiceTests
{
    [Fact]
    public void ToolFacade_ReusesApplicationOfferRecommendationAndSimulationServices()
    {
        var store = new ApplicationStore();
        var validationService = new ValidationService();
        var calculationService = new MortgageCalculationService();
        var settings = new MockOfferSettings { ReferenceRate = 3.5m };
        IBankAdapter[] adapters =
        [
            new BankAAdapter(calculationService, settings),
            new BankBAdapter(calculationService, settings),
            new BankCAdapter(calculationService, settings)
        ];
        var progressService = new ApplicationProgressService(validationService);
        var tools = new ApplicationToolService(
            new ApplicationService(store, validationService),
            new OfferService(store, validationService, adapters),
            new RecommendationService(store),
            new ScenarioSimulationService(store, validationService, adapters),
            new ApplicationSummaryService(store, new ApplicationProgressService(validationService)),
            new ApplicationSubmissionService(store, validationService));

        var application = tools.CreateApplication();
        Assert.NotNull(tools.GetApplicationState(application.Id));

        Assert.NotNull(tools.UpdatePersonalInfo(application.Id, new PersonalInfoRequest
        {
            FirstName = "Alex",
            LastName = "Morgan",
            BirthDate = new DateOnly(1990, 1, 1),
            Email = "alex@example.com",
            Phone = "123",
            MaritalStatus = "single",
            Dependants = 0
        }));
        Assert.NotNull(tools.UpdateEmployment(application.Id, new EmploymentInfoRequest
        {
            EmploymentType = "Employed",
            MonthlyNetIncome = 2500m,
            OtherMonthlyIncome = 0m
        })?.Application);
        Assert.NotNull(tools.UpdateFinancialInfo(application.Id, new FinancialInfoRequest
        {
            ExistingLoanPayments = 0m,
            CreditCardLimits = 0m
        })?.Application);
        Assert.NotNull(tools.UpdateProperty(application.Id, new PropertyInfoRequest
        {
            PropertyType = "Apartment",
            Location = "Tallinn",
            PropertyPrice = 170000m,
            DownPayment = 30000m
        })?.Application);

        Assert.True(tools.ValidateApplication(application.Id)!.IsValid);
        Assert.Empty(tools.GetMissingFields(application.Id)!);
        var completedApplication = tools.GetApplicationState(application.Id)!;
        Assert.Equal(100, progressService.GetProgress(completedApplication).CompletionPercentage);
        Assert.Equal(UiAction.ShowOffers, progressService.GetNextUiAction(completedApplication));

        Assert.Equal(3, tools.GenerateOffers(application.Id)!.Offers.Count);
        Assert.Equal(3, tools.GetOffers(application.Id)!.Count);
        Assert.NotNull(tools.GetRecommendation(application.Id)!.Recommendation);
        Assert.NotNull(tools.SimulateScenario(
            application.Id,
            new ScenarioSimulationRequest { DownPayment = 40000m })!.Simulation);
        Assert.NotNull(tools.GetSummary(application.Id));
    }
}
