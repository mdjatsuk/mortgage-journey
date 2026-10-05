using MortgageJourney.Api.Dtos;

namespace MortgageJourney.Api.Services;

public sealed record ScenarioSimulationResult(
    ScenarioSimulationResponse? Simulation,
    ValidationResult Validation,
    string? ErrorCode = null,
    string? ErrorMessage = null);
