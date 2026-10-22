using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed record MortgageScenarioConversionResult(
    MortgageApplication? Application,
    string? ErrorCode,
    string? ErrorMessage,
    IReadOnlyList<ValidationIssue>? Issues = null);
