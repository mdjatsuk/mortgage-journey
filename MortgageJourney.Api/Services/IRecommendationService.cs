using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public interface IRecommendationService
{
    RecommendationResult? GetRecommendation(Guid applicationId);
}
