using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed record OfferGenerationResult(
    IReadOnlyList<MortgageOffer> Offers,
    ValidationResult Validation);
