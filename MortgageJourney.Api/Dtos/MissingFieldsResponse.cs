namespace MortgageJourney.Api.Dtos;

/// <summary>Lists the application fields that are required to complete the current application.</summary>
public sealed record MissingFieldsResponse(bool IsComplete, IReadOnlyList<string> MissingFields);
