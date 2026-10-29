using MortgageJourney.Api.Dtos;

namespace MortgageJourney.Api.Services;

public interface IScenarioValidationService
{
    ValidationResult Validate(MortgageScenarioRequest request);
}
