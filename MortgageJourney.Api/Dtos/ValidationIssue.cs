namespace MortgageJourney.Api.Dtos;

/// <summary>Describes one application validation issue.</summary>
public sealed record ValidationIssue(string Code, string Field, string Message);
