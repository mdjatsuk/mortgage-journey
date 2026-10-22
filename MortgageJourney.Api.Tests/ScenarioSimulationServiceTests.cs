using MortgageJourney.Api.BankAdapters;
using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;
using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class ScenarioSimulationServiceTests
{
    [Fact]
    public void Simulate_IncreasedDownPaymentChangesLoanAndMonthlyPayments()
    {
        var (application, service, _) = CreateService();

        var result = service.Simulate(
            application.Id,
            new ScenarioSimulationRequest { DownPayment = 40000m });

        Assert.NotNull(result);
        Assert.True(result.Validation.IsValid);
        var simulation = Assert.IsType<ScenarioSimulationResponse>(result.Simulation);
        Assert.Equal(220000m, simulation.OriginalLoanAmount);
        Assert.Equal(210000m, simulation.ScenarioLoanAmount);
        Assert.Equal(-10000m, simulation.LoanAmountDifference);
        Assert.Equal(3, simulation.BankComparisons.Count);
        Assert.All(
            simulation.BankComparisons,
            comparison => Assert.True(comparison.MonthlyPaymentDifference < 0m));
    }

    [Fact]
    public void Simulate_DoesNotModifyOriginalApplication()
    {
        var (application, service, store) = CreateService();
        var existingOffer = new MortgageOffer
            {
                BankName = "Existing offer",
                PropertyPrice = 250000m,
                DownPayment = 30000m,
                LoanAmount = 220000m,
                InterestMargin = 1m,
                ReferenceRate = 3.5m,
                TotalInterestRate = 4.5m,
                LoanPeriodYears = 30,
                MonthlyPayment = 1100m,
                TotalRepayment = 396000m,
                TotalInterestCost = 176000m,
                IsEligible = true
            };
        var recommendation = new MortgageRecommendation
        {
            OfferId = existingOffer.Id,
            BankName = existingOffer.BankName,
            Score = 100m,
            ReasonCodes = ["LOWEST_MONTHLY_PAYMENT"]
        };
        store.Execute(application.Id, stored =>
        {
            stored.Offers = [existingOffer];
            stored.Status = ApplicationStatus.OffersGenerated;
            stored.Recommendation = recommendation;
            return new object();
        });

        var original = store.Get(application.Id)!;

        var result = service.Simulate(
            application.Id,
            new ScenarioSimulationRequest
            {
                PropertyPrice = 260000m,
                DownPayment = 40000m,
                LoanPeriodYears = 20
            });

        Assert.NotNull(result);
        Assert.True(result.Validation.IsValid);
        var after = store.Get(application.Id)!;
        Assert.Equal(original.PropertyInfo.PropertyPrice, after.PropertyInfo.PropertyPrice);
        Assert.Equal(original.PropertyInfo.DownPayment, after.PropertyInfo.DownPayment);
        Assert.Equal(original.Status, after.Status);
        Assert.Equal(original.Offers.Select(offer => offer.Id), after.Offers.Select(offer => offer.Id));
        Assert.Equal(original.Recommendation!.OfferId, after.Recommendation!.OfferId);
    }

    [Fact]
    public void Simulate_InvalidScenarioReturnsStructuredValidationWithoutMutation()
    {
        var (application, service, store) = CreateService();
        var originalPrice = application.PropertyInfo.PropertyPrice;
        var originalDownPayment = application.PropertyInfo.DownPayment;

        var result = service.Simulate(
            application.Id,
            new ScenarioSimulationRequest { DownPayment = 300000m });

        Assert.NotNull(result);
        Assert.Null(result.Simulation);
        Assert.False(result.Validation.IsValid);
        Assert.Contains(
            result.Validation.Issues,
            issue => issue.Code == "INVALID_DOWN_PAYMENT");
        Assert.Equal(originalPrice, store.Get(application.Id)!.PropertyInfo.PropertyPrice);
        Assert.Equal(originalDownPayment, store.Get(application.Id)!.PropertyInfo.DownPayment);
    }

    [Fact]
    public void Simulate_LoanPeriodOverrideChangesOfferTerms()
    {
        var (application, service, _) = CreateService();

        var result = service.Simulate(
            application.Id,
            new ScenarioSimulationRequest { LoanPeriodYears = 20 });

        Assert.NotNull(result);
        Assert.True(result.Validation.IsValid);
        var simulation = Assert.IsType<ScenarioSimulationResponse>(result.Simulation);
        Assert.All(simulation.BankComparisons, comparison =>
            Assert.Equal(20, comparison.ScenarioOffer.LoanPeriodYears));
    }

    [Fact]
    public void Simulate_InvalidLoanPeriodReturnsValidationIssue()
    {
        var (application, service, _) = CreateService();

        var result = service.Simulate(
            application.Id,
            new ScenarioSimulationRequest { LoanPeriodYears = 31 });

        Assert.NotNull(result);
        Assert.Null(result.Simulation);
        Assert.Contains(
            result.Validation.Issues,
            issue => issue.Code == "INVALID_LOAN_PERIOD");
    }

    [Fact]
    public void Simulate_UnknownApplicationReturnsNull()
    {
        var (_, service, _) = CreateService();

        Assert.Null(service.Simulate(Guid.NewGuid(), new ScenarioSimulationRequest()));
    }

    private static (
        MortgageApplication Application,
        ScenarioSimulationService Service,
        ApplicationStore Store)
        CreateService()
    {
        var store = new ApplicationStore();
        var application = store.Create("test-user");
        store.Execute(application.Id, stored =>
        {
            stored.PersonalInfo.FirstName = "Alex";
            stored.PersonalInfo.LastName = "Morgan";
            stored.PersonalInfo.BirthDate = new DateOnly(1990, 1, 15);
            stored.PersonalInfo.Email = "alex@example.com";
            stored.PersonalInfo.Phone = "+358401234567";
            stored.PersonalInfo.MaritalStatus = "Single";
            stored.EmploymentInfo.EmploymentType = "Employed";
            stored.EmploymentInfo.MonthlyNetIncome = 3500m;
            stored.FinancialInfo.ExistingLoanPayments = 0m;
            stored.PropertyInfo.PropertyType = "Apartment";
            stored.PropertyInfo.Location = "Helsinki";
            stored.PropertyInfo.PropertyPrice = 250000m;
            stored.PropertyInfo.DownPayment = 30000m;
            return new object();
        });
        application = store.Get(application.Id)!;

        var calculationService = new MortgageCalculationService();
        var settings = new MockOfferSettings { ReferenceRate = 3.5m };
        IBankAdapter[] adapters =
        [
            new BankAAdapter(calculationService, settings),
            new BankBAdapter(calculationService, settings),
            new BankCAdapter(calculationService, settings)
        ];

        return (
            application,
            new ScenarioSimulationService(store, new ValidationService(), adapters),
            store);
    }
}
