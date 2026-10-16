using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public interface IMortgageAffordabilityService
{
    MortgageAffordabilityResult Assess(
        MortgageScenario scenario,
        MortgageOffer offer);
}
