namespace MortgageJourney.Api.Models;

public class MortgageApplication
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string OwnerUserId { get; set; } = string.Empty;

    public ApplicationStatus Status { get; set; } = ApplicationStatus.Draft;

    public int? LoanPeriodYears { get; set; }

    public Guid? SelectedOfferId { get; set; }

    public DateTimeOffset? SubmittedAt { get; set; }

    public PersonalInfo PersonalInfo { get; set; } = new();

    public EmploymentInfo EmploymentInfo { get; set; } = new();

    public FinancialInfo FinancialInfo { get; set; } = new();

    public PropertyInfo PropertyInfo { get; set; } = new();

    public List<MortgageOffer> Offers { get; set; } = [];

    public MortgageRecommendation? Recommendation { get; set; }
}

public class PersonalInfo
{
    public string? FirstName { get; set; }

    public string? LastName { get; set; }

    public DateOnly? BirthDate { get; set; }

    public string? Email { get; set; }

    public string? Phone { get; set; }

    public string? MaritalStatus { get; set; }

    public int? Dependants { get; set; }
}

public class EmploymentInfo
{
    public string? EmploymentType { get; set; }

    public decimal? MonthlyNetIncome { get; set; }

    public decimal? OtherMonthlyIncome { get; set; }
}

public class FinancialInfo
{
    public decimal? ExistingLoanPayments { get; set; }

    public decimal? CreditCardLimits { get; set; }
}

public class PropertyInfo
{
    public string? PropertyType { get; set; }

    public string? Location { get; set; }

    public decimal? PropertyPrice { get; set; }

    public decimal? DownPayment { get; set; }
}