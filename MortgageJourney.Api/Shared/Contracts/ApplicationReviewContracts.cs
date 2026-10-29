using MortgageJourney.Api.Models;
using System.ComponentModel.DataAnnotations;

namespace MortgageJourney.Api.Dtos;

/// <summary>Identifies the current simulated offer selected by the applicant.</summary>
public sealed record SelectApplicationOfferRequest
{
    [Required]
    public required Guid OfferId { get; init; }
}

/// <summary>Explicit confirmation and document-warning acknowledgment for simulated submission.</summary>
public sealed record SubmitApplicationRequest
{
    public bool Confirmed { get; init; }

    public bool AcknowledgeDocumentWarnings { get; init; }
}

/// <summary>Application information and deterministic readiness details for applicant review.</summary>
public sealed record ApplicationReviewResponse(
    Guid ApplicationId,
    ApplicationStatus Status,
    PersonalInfoResponse PersonalInfo,
    EmploymentInfoResponse EmploymentInfo,
    FinancialInfoResponse FinancialInfo,
    PropertyInfoResponse PropertyInfo,
    decimal? LoanAmount,
    int? LoanPeriodYears,
    IReadOnlyList<MortgageOfferResponse> Offers,
    MortgageRecommendationResponse? Recommendation,
    Guid? SelectedOfferId,
    MortgageOfferResponse? SelectedOffer,
    IReadOnlyList<ApplicationReviewDocumentResponse> Documents,
    IReadOnlyList<ValidationIssue> ValidationIssues,
    IReadOnlyList<string> MissingRequiredFields,
    bool CanSubmit,
    IReadOnlyList<ApplicationReviewIssue> BlockingIssues,
    IReadOnlyList<string> Warnings);

/// <summary>Document metadata and advisory analysis warnings without extracted document content.</summary>
public sealed record ApplicationReviewDocumentResponse(
    Guid DocumentId,
    string MediaType,
    long SizeBytes,
    DateTimeOffset UploadedAt,
    string ProcessingStatus,
    string? AnalysisStatus,
    bool AnalysisIsStale,
    IReadOnlyList<string> Warnings);

/// <summary>A deterministic issue that currently prevents simulated submission.</summary>
public sealed record ApplicationReviewIssue(
    string Code,
    string? Field,
    string Message);
