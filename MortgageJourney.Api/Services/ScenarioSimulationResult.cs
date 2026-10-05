using MortgageJourney.Api.Dtos;

namespace MortgageJourney.Api.Services;

public sealed record ScenarioSimulationResult(
    ScenarioSimulationResponse? Simulation,
    ValidationResult Validation);
