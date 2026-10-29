using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public interface ICopilotService
{
    CopilotResponse? GetResponse(Guid applicationId, string ownerUserId);
}
