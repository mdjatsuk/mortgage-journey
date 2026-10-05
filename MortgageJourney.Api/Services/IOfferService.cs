using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public interface IOfferService
{
    OfferGenerationResult? GenerateOffers(Guid applicationId);

    IReadOnlyList<MortgageOffer>? GetOffers(Guid applicationId);
}
