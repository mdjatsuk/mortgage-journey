using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public interface IMortgageScenarioService
{
    MortgageScenarioResult CreateScenario(MortgageScenarioRequest request);

    MortgageScenarioConversionResult ConvertToApplication(
        Guid scenarioId,
        string conversionToken,
        string ownerUserId);

    MortgageScenario? GetScenario(Guid scenarioId);

    MortgageScenarioDetails? GetScenarioDetails(Guid scenarioId);

    MortgageScenarioResult? UpdateScenario(Guid scenarioId, MortgageScenarioRequest request);

    OfferGenerationResult? GenerateOffers(Guid scenarioId);
}
