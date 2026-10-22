using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public interface ISampleApplicationService
{
    MortgageApplication CreateSampleApplication(string ownerUserId);
}
