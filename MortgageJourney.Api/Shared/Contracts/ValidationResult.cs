namespace MortgageJourney.Api.Dtos;

/// <summary>Contains the result of validating an application.</summary>
public sealed record ValidationResult(bool IsValid, IReadOnlyList<ValidationIssue> Issues);
