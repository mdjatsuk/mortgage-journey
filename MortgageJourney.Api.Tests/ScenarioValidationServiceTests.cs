using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class ScenarioValidationServiceTests
{
    private readonly ScenarioValidationService _service = new();

    [Fact]
    public void Validate_CompleteGuestScenarioIsValidWithoutPersonalInformation()
    {
        var result = _service.Validate(ValidRequest());

        Assert.True(result.IsValid);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Validate_MissingRequiredFieldsReturnsStructuredIssues()
    {
        var result = _service.Validate(new MortgageScenarioRequest());

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, issue => issue.Code == "MISSING_PROPERTY_PRICE");
        Assert.Contains(result.Issues, issue => issue.Code == "MISSING_DOWN_PAYMENT");
        Assert.Contains(result.Issues, issue => issue.Code == "MISSING_LOAN_PERIOD");
        Assert.Contains(result.Issues, issue => issue.Code == "MISSING_MONTHLY_INCOME");
        Assert.Contains(result.Issues, issue => issue.Code == "MISSING_EXISTING_LOAN_PAYMENTS");
        Assert.DoesNotContain(
            result.Issues,
            issue => issue.Field.Contains("personalInfo", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_InvalidNumericValuesReturnsStructuredIssues()
    {
        var result = _service.Validate(ValidRequest() with
        {
            PropertyPrice = 0m,
            DownPayment = -1m,
            LoanPeriodYears = 31,
            MonthlyNetIncome = 100001m,
            ExistingLoanPayments = -1m,
            OtherMonthlyIncome = 100001m
        });

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, issue => issue.Code == "INVALID_PROPERTY_PRICE");
        Assert.Contains(result.Issues, issue => issue.Code == "INVALID_DOWN_PAYMENT");
        Assert.Contains(result.Issues, issue => issue.Code == "INVALID_LOAN_PERIOD");
        Assert.Contains(result.Issues, issue => issue.Code == "INVALID_MONTHLY_INCOME");
        Assert.Contains(result.Issues, issue => issue.Code == "INVALID_EXISTING_LOAN_PAYMENTS");
        Assert.Contains(result.Issues, issue => issue.Code == "INVALID_OTHER_MONTHLY_INCOME");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(99999)]
    public void Validate_DownPaymentBelowPropertyPriceIsValid(decimal downPayment)
    {
        var result = _service.Validate(ValidRequest() with { DownPayment = downPayment });

        Assert.DoesNotContain(result.Issues, issue => issue.Code == "INVALID_DOWN_PAYMENT");
    }

    [Theory]
    [InlineData(100000)]
    [InlineData(100001)]
    public void Validate_DownPaymentEqualToOrAbovePropertyPriceIsInvalid(decimal downPayment)
    {
        var result = _service.Validate(ValidRequest() with { DownPayment = downPayment });

        Assert.Contains(result.Issues, issue => issue.Code == "INVALID_DOWN_PAYMENT");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(30)]
    public void Validate_LoanPeriodAtSupportedBoundariesIsValid(int loanPeriodYears)
    {
        var result = _service.Validate(ValidRequest() with
        {
            LoanPeriodYears = loanPeriodYears
        });

        Assert.DoesNotContain(result.Issues, issue => issue.Code == "INVALID_LOAN_PERIOD");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(31)]
    public void Validate_LoanPeriodOutsideSupportedBoundariesIsInvalid(int loanPeriodYears)
    {
        var result = _service.Validate(ValidRequest() with
        {
            LoanPeriodYears = loanPeriodYears
        });

        Assert.Contains(result.Issues, issue => issue.Code == "INVALID_LOAN_PERIOD");
    }

    [Fact]
    public void Validate_ExistingFinancialLimitsAreAccepted()
    {
        var result = _service.Validate(ValidRequest() with
        {
            PropertyPrice = 10000000m,
            DownPayment = 9999999m,
            MonthlyNetIncome = 100000m,
            ExistingLoanPayments = 100000m,
            OtherMonthlyIncome = 100000m
        });

        Assert.True(result.IsValid);
        Assert.Empty(result.Issues);
    }

    private static MortgageScenarioRequest ValidRequest() =>
        new()
        {
            PropertyPrice = 100000m,
            DownPayment = 20000m,
            LoanPeriodYears = 25,
            MonthlyNetIncome = 3500m,
            ExistingLoanPayments = 250m,
            OtherMonthlyIncome = 0m
        };
}
