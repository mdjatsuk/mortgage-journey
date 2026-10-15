using MortgageJourney.Api.Dtos;

namespace MortgageJourney.Api.Services;

public sealed class ScenarioValidationService : IScenarioValidationService
{
    private const decimal MaximumMonthlyAmount = 100000m;
    private const decimal MaximumPropertyAmount = 10000000m;
    private const int MaximumLoanPeriodYears = 30;

    public ValidationResult Validate(MortgageScenarioRequest request)
    {
        var issues = new List<ValidationIssue>();

        if (request.PropertyPrice is null)
        {
            issues.Add(Missing(
                "MISSING_PROPERTY_PRICE",
                "propertyPrice",
                "Property price is required."));
        }
        else if (request.PropertyPrice <= 0 || request.PropertyPrice > MaximumPropertyAmount)
        {
            issues.Add(new ValidationIssue(
                "INVALID_PROPERTY_PRICE",
                "propertyPrice",
                "Property price must be greater than zero and no more than 10000000."));
        }

        if (request.DownPayment is null)
        {
            issues.Add(Missing(
                "MISSING_DOWN_PAYMENT",
                "downPayment",
                "Down payment is required."));
        }
        else if (request.DownPayment < 0 ||
                 request.DownPayment > MaximumPropertyAmount ||
                 request.PropertyPrice is > 0 && request.DownPayment >= request.PropertyPrice)
        {
            issues.Add(new ValidationIssue(
                "INVALID_DOWN_PAYMENT",
                "downPayment",
                "Down payment must be at least zero and less than the property price."));
        }

        if (request.LoanPeriodYears is null)
        {
            issues.Add(Missing(
                "MISSING_LOAN_PERIOD",
                "loanPeriodYears",
                "Loan period is required."));
        }
        else if (request.LoanPeriodYears is <= 0 or > MaximumLoanPeriodYears)
        {
            issues.Add(new ValidationIssue(
                "INVALID_LOAN_PERIOD",
                "loanPeriodYears",
                "Loan period must be between 1 and 30 years."));
        }

        if (request.MonthlyNetIncome is null)
        {
            issues.Add(Missing(
                "MISSING_MONTHLY_INCOME",
                "monthlyNetIncome",
                "Monthly net income is required."));
        }
        else if (request.MonthlyNetIncome <= 0 ||
                 request.MonthlyNetIncome > MaximumMonthlyAmount)
        {
            issues.Add(new ValidationIssue(
                "INVALID_MONTHLY_INCOME",
                "monthlyNetIncome",
                "Monthly net income must be greater than zero and no more than 100000."));
        }

        if (request.ExistingLoanPayments is null)
        {
            issues.Add(Missing(
                "MISSING_EXISTING_LOAN_PAYMENTS",
                "existingLoanPayments",
                "Existing loan payments are required; enter zero if there are none."));
        }
        else if (request.ExistingLoanPayments < 0 ||
                 request.ExistingLoanPayments > MaximumMonthlyAmount)
        {
            issues.Add(new ValidationIssue(
                "INVALID_EXISTING_LOAN_PAYMENTS",
                "existingLoanPayments",
                "Existing loan payments must be between zero and 100000."));
        }

        if (request.OtherMonthlyIncome is < 0 or > MaximumMonthlyAmount)
        {
            issues.Add(new ValidationIssue(
                "INVALID_OTHER_MONTHLY_INCOME",
                "otherMonthlyIncome",
                "Other monthly income must be between zero and 100000."));
        }

        return new ValidationResult(issues.Count == 0, issues);
    }

    private static ValidationIssue Missing(string code, string field, string message) =>
        new(code, field, message);
}
