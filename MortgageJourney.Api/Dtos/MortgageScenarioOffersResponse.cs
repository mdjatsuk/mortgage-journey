namespace MortgageJourney.Api.Dtos;

public sealed record MortgageScenarioOffersResponse(
    Guid ScenarioId,
    bool IsIndicativeSimulation,
    string Disclosure,
    IReadOnlyList<MortgageOfferResponse> Offers)
{
    public static MortgageScenarioOffersResponse From(
        Guid scenarioId,
        IReadOnlyList<MortgageOfferResponse> offers) =>
        new(
            scenarioId,
            true,
            MortgageScenarioResponse.IndicativeOfferDisclosure,
            offers);
}
