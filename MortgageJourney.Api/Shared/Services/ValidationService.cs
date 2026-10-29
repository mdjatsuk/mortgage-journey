using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;
using EmailAddressAttribute = System.ComponentModel.DataAnnotations.EmailAddressAttribute;

namespace MortgageJourney.Api.Services;

public sealed class ValidationService : IValidationService
{
    private const decimal MaximumMonthlyAmount = 100000m;
    private const decimal MaximumPropertyAmount = 10000000m;

    public ValidationResult Validate(MortgageApplication application)
    {
        var issues = new List<ValidationIssue>();
        issues.AddRange(ValidatePersonalInfo(ToPersonalInfoRequest(application.PersonalInfo)).Issues);
        issues.AddRange(ValidateEmploymentInfo(ToEmploymentInfoRequest(application.EmploymentInfo)).Issues);
        issues.AddRange(ValidateFinancialInfo(ToFinancialInfoRequest(application.FinancialInfo)).Issues);
        issues.AddRange(ValidatePropertyInfo(ToPropertyInfoRequest(application.PropertyInfo)).Issues);
        return Result(issues);
    }

    public IReadOnlyList<string> GetMissingFields(MortgageApplication application) =>
        Validate(application).Issues
            .Where(issue => issue.Code.StartsWith("MISSING_", StringComparison.Ordinal))
            .Select(issue => issue.Field)
            .ToArray();

    public ValidationResult ValidatePersonalInfo(PersonalInfoRequest request)
    {
        var issues = new List<ValidationIssue>();
        AddRequired(issues, request.FirstName, "MISSING_FIRST_NAME", "personalInfo.firstName", "First name");
        AddRequired(issues, request.LastName, "MISSING_LAST_NAME", "personalInfo.lastName", "Last name");

        if (request.BirthDate is null)
            issues.Add(Missing("MISSING_BIRTH_DATE", "personalInfo.birthDate", "Birth date is required."));

        AddRequired(issues, request.Email, "MISSING_EMAIL", "personalInfo.email", "Email");
        if (!string.IsNullOrWhiteSpace(request.Email) &&
            !new EmailAddressAttribute().IsValid(request.Email))
        {
            issues.Add(new ValidationIssue(
                "INVALID_EMAIL",
                "personalInfo.email",
                "A valid email address is required."));
        }

        AddRequired(issues, request.Phone, "MISSING_PHONE", "personalInfo.phone", "Phone");
        AddRequired(issues, request.MaritalStatus, "MISSING_MARITAL_STATUS", "personalInfo.maritalStatus", "Marital status");

        if (request.Dependants is < 0 or > 20)
        {
            issues.Add(new ValidationIssue(
                "INVALID_DEPENDANTS",
                "personalInfo.dependants",
                "Dependants must be between zero and 20."));
        }

        return Result(issues);
    }

    public ValidationResult ValidateEmploymentInfo(EmploymentInfoRequest request)
    {
        var issues = new List<ValidationIssue>();
        AddRequired(issues, request.EmploymentType, "MISSING_EMPLOYMENT_TYPE", "employmentInfo.employmentType", "Employment type");

        if (request.MonthlyNetIncome is null)
        {
            issues.Add(Missing(
                "MISSING_MONTHLY_INCOME",
                "employmentInfo.monthlyNetIncome",
                "Monthly net income is required."));
        }
        else if (request.MonthlyNetIncome <= 0 || request.MonthlyNetIncome > MaximumMonthlyAmount)
        {
            issues.Add(new ValidationIssue(
                "INVALID_MONTHLY_INCOME",
                "employmentInfo.monthlyNetIncome",
                "Monthly net income must be greater than zero and no more than 100000."));
        }

        AddAmountRangeIssue(
            issues,
            request.OtherMonthlyIncome,
            "INVALID_OTHER_MONTHLY_INCOME",
            "employmentInfo.otherMonthlyIncome",
            "Other monthly income must be between zero and 100000.");
        return Result(issues);
    }

    public ValidationResult ValidateFinancialInfo(FinancialInfoRequest request)
    {
        var issues = new List<ValidationIssue>();
        if (request.ExistingLoanPayments is null)
        {
            issues.Add(Missing(
                "MISSING_EXISTING_LOAN_PAYMENTS",
                "financialInfo.existingLoanPayments",
                "Existing loan payments are required; enter zero if there are none."));
        }

        AddAmountRangeIssue(
            issues,
            request.ExistingLoanPayments,
            "INVALID_EXISTING_LOAN_PAYMENTS",
            "financialInfo.existingLoanPayments",
            "Existing loan payments must be between zero and 100000.");
        AddAmountRangeIssue(
            issues,
            request.CreditCardLimits,
            "INVALID_CREDIT_CARD_LIMITS",
            "financialInfo.creditCardLimits",
            "Credit card limits must be between zero and 100000.");
        return Result(issues);
    }

    public ValidationResult ValidatePropertyInfo(PropertyInfoRequest request)
    {
        var issues = new List<ValidationIssue>();
        AddRequired(issues, request.PropertyType, "MISSING_PROPERTY_TYPE", "propertyInfo.propertyType", "Property type");
        AddRequired(issues, request.Location, "MISSING_PROPERTY_LOCATION", "propertyInfo.location", "Property location");

        if (request.PropertyPrice is null)
        {
            issues.Add(Missing(
                "MISSING_PROPERTY_PRICE",
                "propertyInfo.propertyPrice",
                "Property price is required."));
        }
        else if (request.PropertyPrice <= 0 || request.PropertyPrice > MaximumPropertyAmount)
        {
            issues.Add(new ValidationIssue(
                "INVALID_PROPERTY_PRICE",
                "propertyInfo.propertyPrice",
                "Property price must be greater than zero and no more than 10000000."));
        }

        if (request.DownPayment is null)
        {
            issues.Add(Missing(
                "MISSING_DOWN_PAYMENT",
                "propertyInfo.downPayment",
                "Down payment is required."));
        }
        else if (request.DownPayment < 0 ||
                 request.DownPayment > MaximumPropertyAmount ||
                 request.PropertyPrice is not null && request.DownPayment > request.PropertyPrice)
        {
            issues.Add(new ValidationIssue(
                "INVALID_DOWN_PAYMENT",
                "propertyInfo.downPayment",
                "Down payment must be between zero and the property price."));
        }

        return Result(issues);
    }

    private static PersonalInfoRequest ToPersonalInfoRequest(PersonalInfo info) =>
        new()
        {
            FirstName = info.FirstName,
            LastName = info.LastName,
            BirthDate = info.BirthDate,
            Email = info.Email,
            Phone = info.Phone,
            MaritalStatus = info.MaritalStatus,
            Dependants = info.Dependants
        };

    private static EmploymentInfoRequest ToEmploymentInfoRequest(EmploymentInfo info) =>
        new()
        {
            EmploymentType = info.EmploymentType,
            MonthlyNetIncome = info.MonthlyNetIncome,
            OtherMonthlyIncome = info.OtherMonthlyIncome
        };

    private static FinancialInfoRequest ToFinancialInfoRequest(FinancialInfo info) =>
        new()
        {
            ExistingLoanPayments = info.ExistingLoanPayments,
            CreditCardLimits = info.CreditCardLimits
        };

    private static PropertyInfoRequest ToPropertyInfoRequest(PropertyInfo info) =>
        new()
        {
            PropertyType = info.PropertyType,
            Location = info.Location,
            PropertyPrice = info.PropertyPrice,
            DownPayment = info.DownPayment
        };

    private static void AddRequired(
        ICollection<ValidationIssue> issues,
        string? value,
        string code,
        string field,
        string label)
    {
        if (string.IsNullOrWhiteSpace(value))
            issues.Add(Missing(code, field, $"{label} is required."));
    }

    private static void AddAmountRangeIssue(
        ICollection<ValidationIssue> issues,
        decimal? value,
        string code,
        string field,
        string message)
    {
        if (value is < 0 or > MaximumMonthlyAmount)
            issues.Add(new ValidationIssue(code, field, message));
    }

    private static ValidationIssue Missing(string code, string field, string message) =>
        new(code, field, message);

    private static ValidationResult Result(IReadOnlyList<ValidationIssue> issues) =>
        new(issues.Count == 0, issues);
}
