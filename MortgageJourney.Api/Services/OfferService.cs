using MortgageJourney.Api.BankAdapters;
using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed class OfferService(
    ApplicationStore store,
    IValidationService validationService,
    IEnumerable<IBankAdapter> bankAdapters) : IOfferService
{
    public OfferGenerationResult? GenerateOffers(Guid applicationId)
    {
        return store.Execute(applicationId, application =>
        {
            var validation = validationService.Validate(application);
            if (!validation.IsValid)
                return new OfferGenerationResult([], validation);

            var offers = bankAdapters
                .Select(adapter => adapter.GenerateOffer(application))
                .ToArray();

            application.Offers = offers.ToList();
            application.Recommendation = null;
            application.Status = ApplicationStatus.OffersGenerated;

            return new OfferGenerationResult(offers, validation);
        });
    }

    public IReadOnlyList<MortgageOffer>? GetOffers(Guid applicationId)
    {
        return store.Execute(applicationId, application => application.Offers.ToArray());
    }
}
