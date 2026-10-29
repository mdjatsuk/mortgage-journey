using MortgageJourney.Api.Services;

namespace MortgageJourney.Api.Dtos;

public sealed record MortgageScenarioOffersResponse(
    Guid ScenarioId,
    bool IsIndicativeSimulation,
    string Disclosure,
    IReadOnlyList<MortgageScenarioOfferResponse> Offers)
{
    public static MortgageScenarioOffersResponse From(
        Guid scenarioId,
        IReadOnlyList<MortgageScenarioOfferAssessment> assessedOffers) =>
        new(
            scenarioId,
            true,
            MortgageScenarioResponse.IndicativeOfferDisclosure,
            assessedOffers.Select(MortgageScenarioOfferResponse.From).ToArray());
}
