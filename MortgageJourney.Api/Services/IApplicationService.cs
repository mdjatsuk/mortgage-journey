using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public interface IApplicationService
{
    MortgageApplication CreateApplication(string ownerUserId);

    MortgageApplication CreateApplicationFromScenario(
        string ownerUserId,
        MortgageScenario scenario);

    MortgageApplication? GetApplication(Guid id);

    ApplicationUpdateResult? UpdatePersonalInfo(Guid id, PersonalInfoRequest request);

    ApplicationUpdateResult? UpdateEmploymentInfo(Guid id, EmploymentInfoRequest request);

    ApplicationUpdateResult? UpdateFinancialInfo(Guid id, FinancialInfoRequest request);

    ApplicationUpdateResult? UpdatePropertyInfo(Guid id, PropertyInfoRequest request);

    IReadOnlyList<string>? GetMissingFields(Guid id);

    ValidationResult? Validate(Guid id);
}
