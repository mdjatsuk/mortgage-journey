namespace MortgageJourney.Api.Dtos;

/// <summary>Provides a consistent machine-readable API error response.</summary>
public sealed record ApiErrorResponse(
    string Code,
    string Message,
    IReadOnlyList<ValidationIssue> Issues);
