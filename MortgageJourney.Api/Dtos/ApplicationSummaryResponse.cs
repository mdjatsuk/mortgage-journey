using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Dtos;

/// <summary>Contains the relevant application data and current simulated offer results.</summary>
public sealed record ApplicationSummaryResponse(
    Guid Id,
    string CurrentStep,
    ApplicationStatus Status,
    ApplicantSummary Applicant,
    EmploymentSummary Employment,
    FinancialSummary Financial,
    PropertySummary Property,
    decimal? LoanAmount,
    IReadOnlyList<MortgageOfferResponse> Offers,
    MortgageRecommendationResponse? Recommendation)
{
    public Guid? SelectedOfferId { get; init; }

    public MortgageOfferResponse? SelectedOffer { get; init; }
}

/// <summary>Summarizes the applicant's personal information.</summary>
public sealed record ApplicantSummary(
    string? FirstName,
    string? LastName,
    DateOnly? BirthDate,
    string? Email,
    string? Phone,
    string? MaritalStatus,
    int? Dependants);

/// <summary>Summarizes the applicant's income information.</summary>
public sealed record EmploymentSummary(
    string? EmploymentType,
    decimal? MonthlyNetIncome,
    decimal? OtherMonthlyIncome);

/// <summary>Summarizes the applicant's liabilities.</summary>
public sealed record FinancialSummary(
    decimal? ExistingLoanPayments,
    decimal? CreditCardLimits);

/// <summary>Summarizes the property information.</summary>
public sealed record PropertySummary(
    string? PropertyType,
    string? Location,
    decimal? PropertyPrice,
    decimal? DownPayment);
