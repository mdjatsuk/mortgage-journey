using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed record MortgageScenarioOfferAssessment(
    MortgageOffer Offer,
    MortgageAffordabilityResult Assessment);

public sealed record MortgageScenarioDetails(
    MortgageScenario Scenario,
    IReadOnlyList<MortgageScenarioOfferAssessment> AssessedOffers);
