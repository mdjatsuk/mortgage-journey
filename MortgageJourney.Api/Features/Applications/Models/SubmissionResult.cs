using MortgageJourney.Api.Dtos;

namespace MortgageJourney.Api.Services;

public sealed record SubmissionResult(
    ApplicationSubmissionConfirmation? Confirmation,
    string? ErrorCode,
    string? ErrorMessage,
    IReadOnlyList<ValidationIssue> Issues);
