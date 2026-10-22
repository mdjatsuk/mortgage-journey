using MortgageJourney.Api.Models;
using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class RecommendationServiceTests
{
    [Fact]
    public void GetRecommendation_ExcludesIneligibleOffersAndSelectsHighestScoringEligibleOffer()
    {
        var (application, service, _) = CreateService();

        var result = service.GetRecommendation(application.Id);

        Assert.NotNull(result);
        Assert.Null(result.ErrorCode);
        var recommendation = Assert.IsType<MortgageRecommendation>(result.Recommendation);
        Assert.Equal("Bank Alpha", recommendation.BankName);
        Assert.Equal(application.Offers[0].Id, recommendation.OfferId);
        Assert.Equal(95m, recommendation.Score);
        Assert.DoesNotContain("Ineligible Bank", recommendation.BankName);
    }

    [Fact]
    public void GetRecommendation_ReturnsSupportedReasonCodes()
    {
        var (application, service, _) = CreateService();

        var result = service.GetRecommendation(application.Id);

        var recommendation = Assert.IsType<MortgageRecommendation>(result!.Recommendation);
        Assert.Equal(
            ["LOWEST_MONTHLY_PAYMENT", "LOWEST_TOTAL_COST", "LONGER_REPAYMENT_PERIOD"],
            recommendation.ReasonCodes);
        Assert.DoesNotContain("LOWEST_INTEREST_RATE", recommendation.ReasonCodes);
    }

    [Fact]
    public void GetRecommendation_IsDeterministicAndPersistsWithoutSelectingOffer()
    {
        var (application, service, store) = CreateService();

        var first = service.GetRecommendation(application.Id);
        var second = service.GetRecommendation(application.Id);

        var firstRecommendation = Assert.IsType<MortgageRecommendation>(first!.Recommendation);
        var secondRecommendation = Assert.IsType<MortgageRecommendation>(second!.Recommendation);
        Assert.Equal(firstRecommendation.OfferId, secondRecommendation.OfferId);
        Assert.Equal(firstRecommendation.BankName, secondRecommendation.BankName);
        Assert.Equal(firstRecommendation.Score, secondRecommendation.Score);
        Assert.Equal(firstRecommendation.ReasonCodes, secondRecommendation.ReasonCodes);
        var stored = store.Get(application.Id)!;
        Assert.Equal(firstRecommendation.OfferId, stored.Recommendation!.OfferId);
        Assert.Equal(ApplicationStatus.OffersGenerated, stored.Status);
    }

    [Fact]
    public void GetRecommendation_ReportsWhenNoOffersHaveBeenGenerated()
    {
        var store = new ApplicationStore();
        var application = store.Create("test-user");
        var service = new RecommendationService(store);

        var result = service.GetRecommendation(application.Id);

        Assert.NotNull(result);
        Assert.Null(result.Recommendation);
        Assert.Equal("OFFERS_UNAVAILABLE", result.ErrorCode);
    }

    [Fact]
    public void GetRecommendation_AfterSubmissionReturnsStoredValueWithoutChangingState()
    {
        var (application, service, store) = CreateService();
        var generatedRecommendation = service.GetRecommendation(application.Id)!.Recommendation!;
        store.Execute(application.Id, stored =>
        {
            stored.Status = ApplicationStatus.Submitted;
            return new object();
        });

        var result = service.GetRecommendation(application.Id);

        Assert.Equal(generatedRecommendation.OfferId, result!.Recommendation!.OfferId);
        Assert.Equal(ApplicationStatus.Submitted, store.Get(application.Id)!.Status);
    }

    private static (
        MortgageApplication Application,
        RecommendationService Service,
        ApplicationStore Store) CreateService()
    {
        var store = new ApplicationStore();
        var application = store.Create("test-user");
        store.Execute(application.Id, stored =>
        {
            stored.Offers =
            [
                Offer("Bank Alpha", 4m, 900m, 324000m, 124000m, 30, true),
                Offer("Bank Beta", 3.5m, 1000m, 350000m, 150000m, 25, true),
                Offer("Ineligible Bank", 1m, 100m, 100000m, 0m, 40, false)
            ];
            stored.Status = ApplicationStatus.OffersGenerated;
            return new object();
        });
        application = store.Get(application.Id)!;

        return (application, new RecommendationService(store), store);
    }

    private static MortgageOffer Offer(
        string bankName,
        decimal interestRate,
        decimal monthlyPayment,
        decimal totalRepayment,
        decimal totalInterestCost,
        int loanPeriodYears,
        bool isEligible)
    {
        return new MortgageOffer
        {
            BankName = bankName,
            PropertyPrice = 250000m,
            DownPayment = 40000m,
            LoanAmount = 210000m,
            InterestMargin = interestRate,
            ReferenceRate = 0m,
            TotalInterestRate = interestRate,
            LoanPeriodYears = loanPeriodYears,
            MonthlyPayment = monthlyPayment,
            TotalRepayment = totalRepayment,
            TotalInterestCost = totalInterestCost,
            IsEligible = isEligible
        };
    }
}
