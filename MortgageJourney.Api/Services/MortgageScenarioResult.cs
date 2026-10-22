using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed record MortgageScenarioResult(
    MortgageScenario? Scenario,
    ValidationResult Validation,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    string? ConversionToken = null);
