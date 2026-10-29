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

        const string ownerUserId = "unit-test-user";
        var application = tools.CreateApplication(ownerUserId);
        Assert.NotNull(tools.GetApplicationState(application.Id, ownerUserId));

        Assert.NotNull(tools.UpdatePersonalInfo(application.Id, ownerUserId, new PersonalInfoRequest
        {
            FirstName = "Alex",
            LastName = "Morgan",
            BirthDate = new DateOnly(1990, 1, 1),
            Email = "alex@example.com",
            Phone = "123",
            MaritalStatus = "single",
            Dependants = 0
        }));
        Assert.NotNull(tools.UpdateEmployment(application.Id, ownerUserId, new EmploymentInfoRequest
        {
            EmploymentType = "Employed",
            MonthlyNetIncome = 2500m,
            OtherMonthlyIncome = 0m
        })?.Application);
        Assert.NotNull(tools.UpdateFinancialInfo(application.Id, ownerUserId, new FinancialInfoRequest
        {
            ExistingLoanPayments = 0m,
            CreditCardLimits = 0m
        })?.Application);
        Assert.NotNull(tools.UpdateProperty(application.Id, ownerUserId, new PropertyInfoRequest
        {
            PropertyType = "Apartment",
            Location = "Tallinn",
            PropertyPrice = 170000m,
            DownPayment = 30000m
        })?.Application);

        Assert.True(tools.ValidateApplication(application.Id, ownerUserId)!.IsValid);
        Assert.Empty(tools.GetMissingFields(application.Id, ownerUserId)!);
        var completedApplication = tools.GetApplicationState(application.Id, ownerUserId)!;
        Assert.Equal(100, progressService.GetProgress(completedApplication).CompletionPercentage);
        Assert.Equal(UiAction.ShowOffers, progressService.GetNextUiAction(completedApplication));

        Assert.Equal(3, tools.GenerateOffers(application.Id, ownerUserId)!.Offers.Count);
        Assert.Equal(3, tools.GetOffers(application.Id, ownerUserId)!.Count);
        Assert.NotNull(tools.GetRecommendation(application.Id, ownerUserId)!.Recommendation);
        Assert.NotNull(tools.SimulateScenario(
            application.Id,
            ownerUserId,
            new ScenarioSimulationRequest { DownPayment = 40000m })!.Simulation);
        Assert.NotNull(tools.GetSummary(application.Id, ownerUserId));
        Assert.False(tools.IsOwnedBy(application.Id, "another-user"));
        Assert.Null(tools.GetApplicationState(application.Id, "another-user"));
    }
}
