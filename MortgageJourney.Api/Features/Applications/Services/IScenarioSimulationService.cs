using MortgageJourney.Api.Dtos;

namespace MortgageJourney.Api.Services;

public interface IScenarioSimulationService
{
    ScenarioSimulationResult? Simulate(
        Guid applicationId,
        ScenarioSimulationRequest request);
}
