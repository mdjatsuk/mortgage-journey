using Microsoft.AspNetCore.Mvc;
using MortgageJourney.Api.Controllers;
using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class MortgageEducationControllerTests
{
    private readonly MortgageEducationController _controller =
        new(new MortgageCalculationService());

    [Fact]
    public void ComparesLoanTermsBeforeAnyBankScenarioIsCreated()
    {
        var result = _controller.CompareTerms(new TermExplorationRequest(
            200000m, 40000m, [20, 30]));
        var response = Assert.IsType<TermExplorationResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(160000m, response.Principal);
        Assert.Equal(4.5m, response.AssumedAnnualRate);
        var twenty = response.Options.Single(x => x.Years == 20);
        var thirty = response.Options.Single(x => x.Years == 30);
        Assert.True(twenty.MonthlyPayment > thirty.MonthlyPayment);
        Assert.True(twenty.TotalInterest < thirty.TotalInterest);
        Assert.Contains("Not a real Euribor", response.Disclosure);
    }

    [Theory]
    [InlineData(0, 40000, 20, 30)]
    [InlineData(200000, 200000, 20, 30)]
    [InlineData(200000, 250000, 20, 30)]
    [InlineData(200000, 40000, 0, 30)]
    [InlineData(200000, 40000, 20, 35)]
    [InlineData(200000, 40000, 20, 20)]
    public void RejectsInvalidComparisons(
        decimal price, decimal down, int first, int second)
    {
        var result = _controller.CompareTerms(new TermExplorationRequest(price, down,
            [first, second]));
        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Theory]
    [InlineData(150000, 22500)]
    [InlineData(200000, 30000)]
    [InlineData(250000, 50000)]
    [InlineData(400000, 60000)]
    [InlineData(700000, 150000)]
    [InlineData(1000000, 200000)]
    public void MonthlyPaymentDecreasesAndTotalInterestIncreasesWithLongerTerm(
        decimal price, decimal deposit)
    {
        var result = _controller.CompareTerms(new TermExplorationRequest(price, deposit,
            [10, 20, 30]));
        var response = Assert.IsType<TermExplorationResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.True(response.Options[0].MonthlyPayment > response.Options[1].MonthlyPayment);
        Assert.True(response.Options[1].MonthlyPayment > response.Options[2].MonthlyPayment);
        Assert.True(response.Options[0].TotalInterest < response.Options[1].TotalInterest);
        Assert.True(response.Options[1].TotalInterest < response.Options[2].TotalInterest);
    }
}
