using MortgageJourney.Api.Models;
using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class ApplicationSummaryServiceTests
{
    [Fact]
    public void GetSummary_ReturnsApplicantFinancesPropertyLoanOffersRecommendationAndStatus()
    {
        var store = new ApplicationStore();
        var application = store.Create();
        application.Status = ApplicationStatus.OffersGenerated;
        application.PersonalInfo.FirstName = "Alex";
        application.PersonalInfo.LastName = "Morgan";
        application.PersonalInfo.Email = "alex@example.com";
        application.EmploymentInfo.EmploymentType = "Employed";
        application.EmploymentInfo.MonthlyNetIncome = 3500m;
        application.EmploymentInfo.OtherMonthlyIncome = 250m;
        application.FinancialInfo.ExistingLoanPayments = 150m;
        application.FinancialInfo.CreditCardLimits = 1000m;
        application.PropertyInfo.PropertyType = "Apartment";
        application.PropertyInfo.Location = "Helsinki";
        application.PropertyInfo.PropertyPrice = 250000m;
        application.PropertyInfo.DownPayment = 40000m;
        var offer = new MortgageOffer
        {
            BankName = "Bank Alpha",
            PropertyPrice = 250000m,
            DownPayment = 40000m,
            LoanAmount = 210000m,
            InterestMargin = 1.6m,
            ReferenceRate = 3.5m,
            TotalInterestRate = 5.1m,
            LoanPeriodYears = 30,
            MonthlyPayment = 1000m,
            TotalRepayment = 360000m,
            TotalInterestCost = 150000m,
            IsEligible = true,
            Conditions = ["Simulated condition"]
        };
        var recommendation = new MortgageRecommendation
        {
            OfferId = offer.Id,
            BankName = offer.BankName,
            Score = 100m,
            ReasonCodes = ["LOWEST_MONTHLY_PAYMENT"]
        };
        application.Offers = [offer];
        application.Recommendation = recommendation;

        var summary = new ApplicationSummaryService(store).GetSummary(application.Id);

        Assert.NotNull(summary);
        Assert.Equal(application.Id, summary.Id);
        Assert.Equal(ApplicationStatus.OffersGenerated, summary.Status);
        Assert.Equal("Alex", summary.Applicant.FirstName);
        Assert.Equal(3500m, summary.Employment.MonthlyNetIncome);
        Assert.Equal(150m, summary.Financial.ExistingLoanPayments);
        Assert.Equal(250000m, summary.Property.PropertyPrice);
        Assert.Equal(210000m, summary.LoanAmount);
        Assert.Equal(offer, Assert.Single(summary.Offers));
        Assert.Equal(recommendation, summary.Recommendation);
    }

    [Fact]
    public void GetSummary_ReturnsNullForUnknownApplication()
    {
        var summary = new ApplicationSummaryService(new ApplicationStore())
            .GetSummary(Guid.NewGuid());

        Assert.Null(summary);
    }
}
