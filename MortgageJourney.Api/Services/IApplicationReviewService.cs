using MortgageJourney.Api.Dtos;

namespace MortgageJourney.Api.Services;

public interface IApplicationReviewService
{
    ApplicationReviewResponse? GetReview(Guid applicationId, string ownerUserId);
}
