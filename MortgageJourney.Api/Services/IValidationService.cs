using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public interface IValidationService
{
    ValidationResult Validate(MortgageApplication application);

    IReadOnlyList<string> GetMissingFields(MortgageApplication application);

    ValidationResult ValidatePersonalInfo(PersonalInfoRequest request);

    ValidationResult ValidateEmploymentInfo(EmploymentInfoRequest request);

    ValidationResult ValidateFinancialInfo(FinancialInfoRequest request);

    ValidationResult ValidatePropertyInfo(PropertyInfoRequest request);
}
