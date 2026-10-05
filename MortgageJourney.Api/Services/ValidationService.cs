using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed class ValidationService : IValidationService
{
    public ValidationResult Validate(MortgageApplication application)
    {
        var issues = GetMissingFieldIssues(application).ToList();
        AddRangeIssue(issues, application.FinancialInfo.ExistingLoanPayments,
            "INVALID_EXISTING_LOAN_PAYMENTS", "financialInfo.existingLoanPayments",
            "Existing loan payments must be between zero and 100000.");
        AddRangeIssue(issues, application.FinancialInfo.CreditCardLimits,
            "INVALID_CREDIT_CARD_LIMITS", "financialInfo.creditCardLimits",
            "Credit card limits must be between zero and 100000.");
        AddPropertyIssues(issues, application.PropertyInfo.PropertyPrice,
            application.PropertyInfo.DownPayment);

        if (application.EmploymentInfo.MonthlyNetIncome is <= 0)
        {
            AddMonthlyIncomeIssue(issues);
        }
        else if (application.EmploymentInfo.MonthlyNetIncome > 100000)
        {
            issues.Add(new ValidationIssue(
                "INVALID_MONTHLY_INCOME",
                "employmentInfo.monthlyNetIncome",
                "Monthly net income cannot exceed 100000."));
        }

        return new ValidationResult(issues.Count == 0, issues);
    }

    public IReadOnlyList<string> GetMissingFields(MortgageApplication application)
    {
        return GetMissingFieldIssues(application)
            .Select(issue => issue.Field)
            .ToArray();
    }

    public ValidationResult ValidateEmploymentInfo(EmploymentInfoRequest request)
    {
        var issues = new List<ValidationIssue>();

        if (string.IsNullOrWhiteSpace(request.EmploymentType))
        {
            issues.Add(Missing(
                "MISSING_EMPLOYMENT_TYPE",
                "employmentInfo.employmentType",
                "Employment type is required."));
        }

        if (request.MonthlyNetIncome is null)
        {
            issues.Add(Missing(
                "MISSING_MONTHLY_INCOME",
                "employmentInfo.monthlyNetIncome",
                "Monthly net income is required."));
        }
        else if (request.MonthlyNetIncome <= 0)
        {
            AddMonthlyIncomeIssue(issues);
        }
        else if (request.MonthlyNetIncome > 100000)
        {
            issues.Add(new ValidationIssue(
                "INVALID_MONTHLY_INCOME",
                "employmentInfo.monthlyNetIncome",
                "Monthly net income cannot exceed 100000."));
        }

        return new ValidationResult(issues.Count == 0, issues);
    }

    public ValidationResult ValidateFinancialInfo(FinancialInfoRequest request)
    {
        var issues = new List<ValidationIssue>();
        AddRangeIssue(issues, request.ExistingLoanPayments,
            "INVALID_EXISTING_LOAN_PAYMENTS", "financialInfo.existingLoanPayments",
            "Existing loan payments must be between zero and 100000.");
        AddRangeIssue(issues, request.CreditCardLimits,
            "INVALID_CREDIT_CARD_LIMITS", "financialInfo.creditCardLimits",
            "Credit card limits must be between zero and 100000.");

        return new ValidationResult(issues.Count == 0, issues);
    }

    public ValidationResult ValidatePropertyInfo(PropertyInfoRequest request)
    {
        var issues = new List<ValidationIssue>();

        if (request.PropertyPrice is null)
        {
            issues.Add(new ValidationIssue(
                "MISSING_PROPERTY_PRICE",
                "propertyInfo.propertyPrice",
                "Property price is required."));
        }
        else if (request.PropertyPrice <= 0)
        {
            issues.Add(new ValidationIssue(
                "INVALID_PROPERTY_PRICE",
                "propertyInfo.propertyPrice",
                "Property price must be greater than zero."));
        }
        else if (request.PropertyPrice > 10000000)
        {
            issues.Add(new ValidationIssue(
                "INVALID_PROPERTY_PRICE",
                "propertyInfo.propertyPrice",
                "Property price cannot exceed 10000000."));
        }

        if (request.DownPayment is null)
        {
            issues.Add(new ValidationIssue(
                "MISSING_DOWN_PAYMENT",
                "propertyInfo.downPayment",
                "Down payment is required."));
        }
        else if (request.DownPayment < 0 ||
                 request.PropertyPrice is not null && request.DownPayment > request.PropertyPrice)
        {
            issues.Add(new ValidationIssue(
                "INVALID_DOWN_PAYMENT",
                "propertyInfo.downPayment",
                "Down payment must be non-negative and cannot exceed the property price."));
        }
        else if (request.DownPayment > 10000000)
        {
            issues.Add(new ValidationIssue(
                "INVALID_DOWN_PAYMENT",
                "propertyInfo.downPayment",
                "Down payment cannot exceed 10000000."));
        }

        return new ValidationResult(issues.Count == 0, issues);
    }

    private static IEnumerable<ValidationIssue> GetMissingFieldIssues(
        MortgageApplication application)
    {
        var personalInfo = application.PersonalInfo;
        if (string.IsNullOrWhiteSpace(personalInfo.FirstName))
            yield return Missing("MISSING_FIRST_NAME", "personalInfo.firstName", "First name is required.");
        if (string.IsNullOrWhiteSpace(personalInfo.LastName))
            yield return Missing("MISSING_LAST_NAME", "personalInfo.lastName", "Last name is required.");
        if (personalInfo.BirthDate is null)
            yield return Missing("MISSING_BIRTH_DATE", "personalInfo.birthDate", "Birth date is required.");
        if (string.IsNullOrWhiteSpace(personalInfo.Email))
            yield return Missing("MISSING_EMAIL", "personalInfo.email", "Email is required.");
        if (string.IsNullOrWhiteSpace(personalInfo.Phone))
            yield return Missing("MISSING_PHONE", "personalInfo.phone", "Phone is required.");
        if (string.IsNullOrWhiteSpace(personalInfo.MaritalStatus))
            yield return Missing("MISSING_MARITAL_STATUS", "personalInfo.maritalStatus", "Marital status is required.");

        if (string.IsNullOrWhiteSpace(application.EmploymentInfo.EmploymentType))
            yield return Missing(
                "MISSING_EMPLOYMENT_TYPE",
                "employmentInfo.employmentType",
                "Employment type is required.");
        if (application.EmploymentInfo.MonthlyNetIncome is null)
            yield return Missing(
                "MISSING_MONTHLY_INCOME",
                "employmentInfo.monthlyNetIncome",
                "Monthly net income is required.");

        if (application.FinancialInfo.ExistingLoanPayments is null)
            yield return Missing(
                "MISSING_EXISTING_LOAN_PAYMENTS",
                "financialInfo.existingLoanPayments",
                "Existing loan payments are required; enter zero if there are none.");

        if (string.IsNullOrWhiteSpace(application.PropertyInfo.PropertyType))
            yield return Missing("MISSING_PROPERTY_TYPE", "propertyInfo.propertyType", "Property type is required.");
        if (string.IsNullOrWhiteSpace(application.PropertyInfo.Location))
            yield return Missing("MISSING_PROPERTY_LOCATION", "propertyInfo.location", "Property location is required.");
        if (application.PropertyInfo.PropertyPrice is null)
            yield return Missing("MISSING_PROPERTY_PRICE", "propertyInfo.propertyPrice", "Property price is required.");
        if (application.PropertyInfo.DownPayment is null)
            yield return Missing("MISSING_DOWN_PAYMENT", "propertyInfo.downPayment", "Down payment is required.");
    }

    private static void AddPropertyIssues(
        ICollection<ValidationIssue> issues,
        decimal? propertyPrice,
        decimal? downPayment)
    {
        if (propertyPrice is <= 0)
        {
            issues.Add(new ValidationIssue(
                "INVALID_PROPERTY_PRICE",
                "propertyInfo.propertyPrice",
                "Property price must be greater than zero."));
        }
        else if (propertyPrice > 10000000)
        {
            issues.Add(new ValidationIssue(
                "INVALID_PROPERTY_PRICE",
                "propertyInfo.propertyPrice",
                "Property price cannot exceed 10000000."));
        }

        if (downPayment is < 0 ||
            downPayment is not null && propertyPrice is not null && downPayment > propertyPrice)
        {
            issues.Add(new ValidationIssue(
                "INVALID_DOWN_PAYMENT",
                "propertyInfo.downPayment",
                "Down payment must be non-negative and cannot exceed the property price."));
        }
        else if (downPayment > 10000000)
        {
            issues.Add(new ValidationIssue(
                "INVALID_DOWN_PAYMENT",
                "propertyInfo.downPayment",
                "Down payment cannot exceed 10000000."));
        }
    }

    private static void AddRangeIssue(
        ICollection<ValidationIssue> issues,
        decimal? value,
        string code,
        string field,
        string message)
    {
        if (value is < 0 or > 100000)
        {
            issues.Add(new ValidationIssue(code, field, message));
        }
    }

    private static void AddMonthlyIncomeIssue(ICollection<ValidationIssue> issues)
    {
        issues.Add(new ValidationIssue(
            "INVALID_MONTHLY_INCOME",
            "employmentInfo.monthlyNetIncome",
            "Monthly net income must be greater than zero."));
    }

    private static ValidationIssue Missing(string code, string field, string message)
    {
        return new ValidationIssue(code, field, message);
    }
}
