using MortgageJourney.Api.Dtos;

namespace MortgageJourney.Api.Services;

public interface IApplicationSummaryService
{
    ApplicationSummaryResponse? GetSummary(Guid applicationId);
}
