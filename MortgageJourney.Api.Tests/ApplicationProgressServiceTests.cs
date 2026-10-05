using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;
using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class ApplicationProgressServiceTests
{
    [Fact]
    public void GetProgress_ReportsCompletionAndNextActionFromMissingFields()
    {
        var application = new MortgageApplication();
        var service = new ApplicationProgressService(new ValidationService());

        var emptyProgress = service.GetProgress(application);

        Assert.Equal(0, emptyProgress.CompletionPercentage);
        Assert.Equal(UiAction.ShowPersonalInfo, service.GetNextUiAction(application));
        Assert.Contains("personalInfo.firstName", service.GetMissingFields(application));

        application.PersonalInfo.FirstName = "Alex";
        application.PersonalInfo.LastName = "Morgan";
        application.PersonalInfo.BirthDate = new DateOnly(1990, 1, 1);
        application.PersonalInfo.Email = "alex@example.com";
        application.PersonalInfo.Phone = "123";
        application.PersonalInfo.MaritalStatus = "single";

        Assert.Equal(46, service.GetCompletionPercentage(application));
        Assert.Equal(UiAction.ShowEmployment, service.GetNextUiAction(application));
    }

    [Fact]
    public void GetNextUiAction_AdvancesAsRequiredFieldsAreCompleted()
    {
        var application = new MortgageApplication
        {
            PersonalInfo = new PersonalInfo
            {
                FirstName = "Alex",
                LastName = "Morgan",
                BirthDate = new DateOnly(1990, 1, 1),
                Email = "alex@example.com",
                Phone = "123",
                MaritalStatus = "single"
            },
            EmploymentInfo = new EmploymentInfo
            {
                EmploymentType = "Employed",
                MonthlyNetIncome = 2500m
            }
        };
        var service = new ApplicationProgressService(new ValidationService());

        Assert.Equal(UiAction.ShowFinancialInfo, service.GetNextUiAction(application));

        application.FinancialInfo.ExistingLoanPayments = 0m;
        Assert.Equal(UiAction.ShowProperty, service.GetNextUiAction(application));

        application.PropertyInfo.PropertyType = "Apartment";
        application.PropertyInfo.Location = "Tallinn";
        application.PropertyInfo.PropertyPrice = 170000m;
        application.PropertyInfo.DownPayment = 30000m;
        application.Status = ApplicationStatus.ReadyForOffers;
        Assert.Equal(100, service.GetCompletionPercentage(application));
        Assert.Equal(UiAction.ShowOffers, service.GetNextUiAction(application));

        application.Offers.Add(new MortgageOffer
        {
            BankName = "Test bank",
            PropertyPrice = 170000m,
            DownPayment = 30000m,
            LoanAmount = 140000m,
            InterestMargin = 1m,
            ReferenceRate = 3m,
            TotalInterestRate = 4m,
            LoanPeriodYears = 30,
            MonthlyPayment = 700m,
            TotalRepayment = 252000m,
            TotalInterestCost = 112000m,
            IsEligible = true
        });
        Assert.Equal(UiAction.ShowComparison, service.GetNextUiAction(application));

        application.Recommendation = new MortgageRecommendation
        {
            OfferId = application.Offers[0].Id,
            BankName = "Test bank",
            Score = 100m
        };
        Assert.Equal(UiAction.ShowRecommendation, service.GetNextUiAction(application));

        application.Status = ApplicationStatus.Submitted;
        Assert.Equal(UiAction.ShowReview, service.GetNextUiAction(application));
    }

    [Fact]
    public void InvalidPresentRequiredValue_ReducesCompletionAndPointsBackToItsSection()
    {
        var application = new MortgageApplication
        {
            PersonalInfo = new PersonalInfo
            {
                FirstName = "Alex",
                LastName = "Morgan",
                BirthDate = new DateOnly(1990, 1, 1),
                Email = "not-an-email",
                Phone = "123",
                MaritalStatus = "single"
            },
            EmploymentInfo = new EmploymentInfo
            {
                EmploymentType = "Employed",
                MonthlyNetIncome = 2500m
            },
            FinancialInfo = new FinancialInfo { ExistingLoanPayments = 0m },
            PropertyInfo = new PropertyInfo
            {
                PropertyType = "Apartment",
                Location = "Tallinn",
                PropertyPrice = 170000m,
                DownPayment = 30000m
            },
            Status = ApplicationStatus.ReadyForOffers
        };
        var service = new ApplicationProgressService(new ValidationService());

        Assert.Equal(92, service.GetCompletionPercentage(application));
        Assert.Equal(UiAction.ShowPersonalInfo, service.GetNextUiAction(application));
        Assert.DoesNotContain("personalInfo.email", service.GetMissingFields(application));
        Assert.Equal("personal-info", service.GetCurrentStep(application));
    }
}
