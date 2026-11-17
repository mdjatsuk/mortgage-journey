using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Dtos;

/// <summary>Stable application state returned by the mortgage API.</summary>
public sealed record ApplicationResponse(
    Guid Id,
    string CurrentStep,
    ApplicationStatus Status,
    PersonalInfoResponse PersonalInfo,
    EmploymentInfoResponse EmploymentInfo,
    FinancialInfoResponse FinancialInfo,
    PropertyInfoResponse PropertyInfo,
    IReadOnlyList<MortgageOfferResponse> Offers,
    MortgageRecommendationResponse? Recommendation)
{
    public static ApplicationResponse From(MortgageApplication application, string currentStep) =>
        new(
            application.Id,
            currentStep,
            application.Status,
            new PersonalInfoResponse(
                application.PersonalInfo.FirstName,
                application.PersonalInfo.LastName,
                application.PersonalInfo.BirthDate,
                application.PersonalInfo.Email,
                application.PersonalInfo.Phone,
                application.PersonalInfo.MaritalStatus,
                application.PersonalInfo.Dependants),
            new EmploymentInfoResponse(
                application.EmploymentInfo.EmploymentType,
                application.EmploymentInfo.MonthlyNetIncome,
                application.EmploymentInfo.OtherMonthlyIncome),
            new FinancialInfoResponse(
                application.FinancialInfo.ExistingLoanPayments,
                application.FinancialInfo.CreditCardLimits),
            new PropertyInfoResponse(
                application.PropertyInfo.PropertyType,
                application.PropertyInfo.Location,
                application.PropertyInfo.PropertyPrice,
                application.PropertyInfo.DownPayment),
            application.Offers.Select(MortgageOfferResponse.From).ToArray(),
            application.Recommendation is null
                ? null
                : MortgageRecommendationResponse.From(application.Recommendation))
        {
            LoanPeriodYears = application.LoanPeriodYears,
            SelectedOfferId = application.SelectedOfferId,
            SelectedOffer = application.Offers
                .Where(offer => offer.Id == application.SelectedOfferId)
                .Select(MortgageOfferResponse.From)
                .SingleOrDefault(),
            SubmittedAt = application.SubmittedAt
        };

    public int? LoanPeriodYears { get; init; }

    public Guid? SelectedOfferId { get; init; }

    public MortgageOfferResponse? SelectedOffer { get; init; }

    public DateTimeOffset? SubmittedAt { get; init; }
}

/// <summary>Personal information returned as part of an application response.</summary>
public sealed record PersonalInfoResponse(
    string? FirstName,
    string? LastName,
    DateOnly? BirthDate,
    string? Email,
    string? Phone,
    string? MaritalStatus,
    int? Dependants);

/// <summary>Employment and income returned as part of an application response.</summary>
public sealed record EmploymentInfoResponse(
    string? EmploymentType,
    decimal? MonthlyNetIncome,
    decimal? OtherMonthlyIncome);

/// <summary>Liabilities returned as part of an application response.</summary>
public sealed record FinancialInfoResponse(
    decimal? ExistingLoanPayments,
    decimal? CreditCardLimits);

/// <summary>Property details returned as part of an application response.</summary>
public sealed record PropertyInfoResponse(
    string? PropertyType,
    string? Location,
    decimal? PropertyPrice,
    decimal? DownPayment);

/// <summary>A simulated mortgage offer returned by the API.</summary>
public sealed record MortgageOfferResponse(
    Guid Id,
    string BankName,
    decimal PropertyPrice,
    decimal DownPayment,
    decimal LoanAmount,
    decimal InterestMargin,
    decimal ReferenceRate,
    decimal TotalInterestRate,
    int LoanPeriodYears,
    decimal MonthlyPayment,
    decimal TotalRepayment,
    decimal TotalInterestCost,
    bool IsEligible,
    IReadOnlyList<string> Conditions)
{
    public static MortgageOfferResponse From(MortgageOffer offer) =>
        new(
            offer.Id,
            offer.BankName,
            offer.PropertyPrice,
            offer.DownPayment,
            offer.LoanAmount,
            offer.InterestMargin,
            offer.ReferenceRate,
            offer.TotalInterestRate,
            offer.LoanPeriodYears,
            offer.MonthlyPayment,
            offer.TotalRepayment,
            offer.TotalInterestCost,
            offer.IsEligible,
            offer.Conditions.ToArray())
        {
            Affordability = offer.Affordability
        };

    /// <summary>Deterministic, advisory DSTI/LTV assessment for this exact offer.</summary>
    public MortgageAffordabilityResult? Affordability { get; init; }
}

/// <summary>A deterministic recommendation for one simulated offer.</summary>
public sealed record MortgageRecommendationResponse(
    Guid OfferId,
    string BankName,
    decimal Score,
    IReadOnlyList<string> ReasonCodes)
{
    public static MortgageRecommendationResponse From(MortgageRecommendation recommendation) =>
        new(
            recommendation.OfferId,
            recommendation.BankName,
            recommendation.Score,
            recommendation.ReasonCodes.ToArray());
}
