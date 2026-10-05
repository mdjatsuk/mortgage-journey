using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed class ApplicationService(
    ApplicationStore store,
    IValidationService validationService) : IApplicationService
{
    public MortgageApplication CreateApplication()
    {
        return store.Create();
    }

    public MortgageApplication? GetApplication(Guid id)
    {
        return store.Get(id);
    }

    public MortgageApplication? UpdatePersonalInfo(Guid id, PersonalInfoRequest request)
    {
        return store.Execute(id, application =>
        {
            application.PersonalInfo.FirstName = request.FirstName;
            application.PersonalInfo.LastName = request.LastName;
            application.PersonalInfo.BirthDate = request.BirthDate;
            application.PersonalInfo.Email = request.Email;
            application.PersonalInfo.Phone = request.Phone;
            application.PersonalInfo.MaritalStatus = request.MaritalStatus;
            application.PersonalInfo.Dependants = request.Dependants;
            application.CurrentStep = "employment";

            UpdateStatus(application);
            application.Recommendation = null;
            return application;
        });
    }

    public ApplicationUpdateResult? UpdateEmploymentInfo(Guid id, EmploymentInfoRequest request)
    {
        return store.Execute(id, application =>
        {
            var validation = validationService.ValidateEmploymentInfo(request);
            if (!validation.IsValid)
                return new ApplicationUpdateResult(null, validation);

            application.EmploymentInfo.EmploymentType = request.EmploymentType;
            application.EmploymentInfo.MonthlyNetIncome = request.MonthlyNetIncome;
            application.EmploymentInfo.OtherMonthlyIncome = request.OtherMonthlyIncome;
            application.CurrentStep = "financial-info";

            UpdateStatus(application);
            application.Recommendation = null;
            return new ApplicationUpdateResult(application, validation);
        });
    }

    public ApplicationUpdateResult? UpdateFinancialInfo(Guid id, FinancialInfoRequest request)
    {
        return store.Execute(id, application =>
        {
            var validation = validationService.ValidateFinancialInfo(request);
            if (!validation.IsValid)
                return new ApplicationUpdateResult(null, validation);

            application.FinancialInfo.ExistingLoanPayments = request.ExistingLoanPayments;
            application.FinancialInfo.CreditCardLimits = request.CreditCardLimits;
            application.CurrentStep = "property";

            UpdateStatus(application);
            application.Recommendation = null;
            return new ApplicationUpdateResult(application, validation);
        });
    }

    public ApplicationUpdateResult? UpdatePropertyInfo(Guid id, PropertyInfoRequest request)
    {
        return store.Execute(id, application =>
        {
            var validation = validationService.ValidatePropertyInfo(request);
            if (!validation.IsValid)
                return new ApplicationUpdateResult(null, validation);

            application.PropertyInfo.PropertyType = request.PropertyType;
            application.PropertyInfo.Location = request.Location;
            application.PropertyInfo.PropertyPrice = request.PropertyPrice;
            application.PropertyInfo.DownPayment = request.DownPayment;
            application.CurrentStep = "offers";

            UpdateStatus(application);
            application.Recommendation = null;
            return new ApplicationUpdateResult(application, validation);
        });
    }

    public IReadOnlyList<string>? GetMissingFields(Guid id)
    {
        return store.Execute(id, application => validationService.GetMissingFields(application));
    }

    public ValidationResult? Validate(Guid id)
    {
        return store.Execute(id, application => validationService.Validate(application));
    }

    private void UpdateStatus(MortgageApplication application)
    {
        application.Offers = [];
        application.Status =
            validationService.Validate(application).IsValid
                ? ApplicationStatus.ReadyForOffers
                : ApplicationStatus.Draft;
    }
}
