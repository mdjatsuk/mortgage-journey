using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed record OfferGenerationResult(
    IReadOnlyList<MortgageOffer> Offers,
    ValidationResult Validation,
    string? ErrorCode = null,
    string? ErrorMessage = null)
{
    public IReadOnlyList<MortgageScenarioOfferAssessment> AssessedOffers { get; init; } = [];
}
