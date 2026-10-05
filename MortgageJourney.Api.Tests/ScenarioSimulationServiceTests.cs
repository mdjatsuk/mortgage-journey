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
        var (application, service) = CreateService();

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
        var (application, service) = CreateService();
        application.Offers =
        [
            new MortgageOffer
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
            }
        ];
        application.Status = ApplicationStatus.OffersGenerated;
        application.Recommendation = new MortgageRecommendation
        {
            OfferId = application.Offers[0].Id,
            BankName = application.Offers[0].BankName,
            Score = 100m,
            ReasonCodes = ["LOWEST_MONTHLY_PAYMENT"]
        };

        var originalPrice = application.PropertyInfo.PropertyPrice;
        var originalDownPayment = application.PropertyInfo.DownPayment;
        var originalOffers = application.Offers.ToArray();
        var originalRecommendation = application.Recommendation;
        var originalStatus = application.Status;
        var originalStep = application.CurrentStep;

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
        Assert.Equal(originalPrice, application.PropertyInfo.PropertyPrice);
        Assert.Equal(originalDownPayment, application.PropertyInfo.DownPayment);
        Assert.Equal(originalStatus, application.Status);
        Assert.Equal(originalStep, application.CurrentStep);
        Assert.Equal(originalOffers, application.Offers);
        Assert.Equal(originalRecommendation, application.Recommendation);
    }

    [Fact]
    public void Simulate_InvalidScenarioReturnsStructuredValidationWithoutMutation()
    {
        var (application, service) = CreateService();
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
        Assert.Equal(originalPrice, application.PropertyInfo.PropertyPrice);
        Assert.Equal(originalDownPayment, application.PropertyInfo.DownPayment);
    }

    [Fact]
    public void Simulate_LoanPeriodOverrideChangesOfferTerms()
    {
        var (application, service) = CreateService();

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
        var (application, service) = CreateService();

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
        var (_, service) = CreateService();

        Assert.Null(service.Simulate(Guid.NewGuid(), new ScenarioSimulationRequest()));
    }

    private static (MortgageApplication Application, ScenarioSimulationService Service)
        CreateService()
    {
        var store = new ApplicationStore();
        var application = store.Create();
        application.PersonalInfo.FirstName = "Alex";
        application.PersonalInfo.LastName = "Morgan";
        application.PersonalInfo.BirthDate = new DateOnly(1990, 1, 15);
        application.PersonalInfo.Email = "alex@example.com";
        application.PersonalInfo.Phone = "+358401234567";
        application.PersonalInfo.MaritalStatus = "Single";
        application.EmploymentInfo.EmploymentType = "Employed";
        application.EmploymentInfo.MonthlyNetIncome = 3500m;
        application.FinancialInfo.ExistingLoanPayments = 0m;
        application.PropertyInfo.PropertyType = "Apartment";
        application.PropertyInfo.Location = "Helsinki";
        application.PropertyInfo.PropertyPrice = 250000m;
        application.PropertyInfo.DownPayment = 30000m;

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
            new ScenarioSimulationService(store, new ValidationService(), adapters));
    }
}
