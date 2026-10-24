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
        var application = store.Create("test-user");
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
        store.Execute(application.Id, stored =>
        {
            stored.Status = ApplicationStatus.OffersGenerated;
            stored.PersonalInfo.FirstName = "Alex";
            stored.PersonalInfo.LastName = "Morgan";
            stored.PersonalInfo.Email = "alex@example.com";
            stored.EmploymentInfo.EmploymentType = "Employed";
            stored.EmploymentInfo.MonthlyNetIncome = 3500m;
            stored.EmploymentInfo.OtherMonthlyIncome = 250m;
            stored.FinancialInfo.ExistingLoanPayments = 150m;
            stored.FinancialInfo.CreditCardLimits = 1000m;
            stored.PropertyInfo.PropertyType = "Apartment";
            stored.PropertyInfo.Location = "Helsinki";
            stored.PropertyInfo.PropertyPrice = 250000m;
            stored.PropertyInfo.DownPayment = 40000m;
            stored.Offers = [offer];
            stored.SelectedOfferId = offer.Id;
            stored.Recommendation = recommendation;
            return new object();
        });
        application = store.Get(application.Id)!;

        var summary = new ApplicationSummaryService(
            store,
            new ApplicationProgressService(new ValidationService()))
            .GetSummary(application.Id);

        Assert.NotNull(summary);
        Assert.Equal(application.Id, summary.Id);
        Assert.Equal(ApplicationStatus.OffersGenerated, summary.Status);
        Assert.Equal("Alex", summary.Applicant.FirstName);
        Assert.Equal(3500m, summary.Employment.MonthlyNetIncome);
        Assert.Equal(150m, summary.Financial.ExistingLoanPayments);
        Assert.Equal(250000m, summary.Property.PropertyPrice);
        Assert.Equal(210000m, summary.LoanAmount);
        Assert.Equal(offer.Id, Assert.Single(summary.Offers).Id);
        Assert.Equal(offer.Id, summary.SelectedOfferId);
        Assert.Equal(offer.Id, summary.SelectedOffer!.Id);
        Assert.Equal(recommendation.OfferId, summary.Recommendation!.OfferId);
    }

    [Fact]
    public void GetSummary_ReturnsNullForUnknownApplication()
    {
        var summary = new ApplicationSummaryService(
            new ApplicationStore(),
            new ApplicationProgressService(new ValidationService()))
            .GetSummary(Guid.NewGuid());

        Assert.Null(summary);
    }
}
