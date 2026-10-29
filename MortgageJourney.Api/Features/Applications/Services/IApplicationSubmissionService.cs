using MortgageJourney.Api.Dtos;

namespace MortgageJourney.Api.Services;

public interface IApplicationSubmissionService
{
    SubmissionResult? Submit(Guid applicationId, SubmitApplicationRequest request);
}
