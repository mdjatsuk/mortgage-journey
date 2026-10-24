using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed class ApplicationService(
    ApplicationStore store,
    IValidationService validationService) : IApplicationService
{
    public MortgageApplication CreateApplication(string ownerUserId)
    {
        return store.Create(ownerUserId);
    }

    public MortgageApplication CreateApplicationFromScenario(
        string ownerUserId,
        MortgageScenario scenario)
    {
        return store.Create(ownerUserId, application =>
        {
            application.PropertyInfo.PropertyPrice = scenario.PropertyPrice;
            application.PropertyInfo.DownPayment = scenario.DownPayment;
            application.EmploymentInfo.MonthlyNetIncome = scenario.MonthlyNetIncome;
            application.EmploymentInfo.OtherMonthlyIncome = scenario.OtherMonthlyIncome;
            application.FinancialInfo.ExistingLoanPayments = scenario.ExistingLoanPayments;
            application.LoanPeriodYears = scenario.LoanPeriodYears;
            UpdateStatus(application);
        });
    }

    public MortgageApplication? GetApplication(Guid id)
    {
        return store.Get(id);
    }

    public ApplicationUpdateResult? UpdatePersonalInfo(Guid id, PersonalInfoRequest request)
    {
        return store.Execute(id, application =>
        {
            var stateError = GetSubmittedStateError(application);
            if (stateError is not null)
                return stateError;

            var validation = validationService.ValidatePersonalInfo(request);
            if (!validation.IsValid)
                return InvalidUpdate(validation);

            application.PersonalInfo.FirstName = request.FirstName;
            application.PersonalInfo.LastName = request.LastName;
            application.PersonalInfo.BirthDate = request.BirthDate;
            application.PersonalInfo.Email = request.Email;
            application.PersonalInfo.Phone = request.Phone;
            application.PersonalInfo.MaritalStatus = request.MaritalStatus;
            application.PersonalInfo.Dependants = request.Dependants;

            UpdateStatus(application);
            application.Recommendation = null;
            application.SelectedOfferId = null;
            return new ApplicationUpdateResult(Snapshot(application), validation);
        });
    }

    public ApplicationUpdateResult? UpdateEmploymentInfo(Guid id, EmploymentInfoRequest request)
    {
        return store.Execute(id, application =>
        {
            var stateError = GetSubmittedStateError(application);
            if (stateError is not null)
                return stateError;

            var validation = validationService.ValidateEmploymentInfo(request);
            if (!validation.IsValid)
                return InvalidUpdate(validation);

            application.EmploymentInfo.EmploymentType = request.EmploymentType;
            application.EmploymentInfo.MonthlyNetIncome = request.MonthlyNetIncome;
            application.EmploymentInfo.OtherMonthlyIncome = request.OtherMonthlyIncome;
            UpdateStatus(application);
            application.Recommendation = null;
            application.SelectedOfferId = null;
            return new ApplicationUpdateResult(Snapshot(application), validation);
        });
    }

    public ApplicationUpdateResult? UpdateFinancialInfo(Guid id, FinancialInfoRequest request)
    {
        return store.Execute(id, application =>
        {
            var stateError = GetSubmittedStateError(application);
            if (stateError is not null)
                return stateError;

            var validation = validationService.ValidateFinancialInfo(request);
            if (!validation.IsValid)
                return InvalidUpdate(validation);

            application.FinancialInfo.ExistingLoanPayments = request.ExistingLoanPayments;
            application.FinancialInfo.CreditCardLimits = request.CreditCardLimits;
            UpdateStatus(application);
            application.Recommendation = null;
            application.SelectedOfferId = null;
            return new ApplicationUpdateResult(Snapshot(application), validation);
        });
    }

    public ApplicationUpdateResult? UpdatePropertyInfo(Guid id, PropertyInfoRequest request)
    {
        return store.Execute(id, application =>
        {
            var stateError = GetSubmittedStateError(application);
            if (stateError is not null)
                return stateError;

            var validation = validationService.ValidatePropertyInfo(request);
            if (!validation.IsValid)
                return InvalidUpdate(validation);

            application.PropertyInfo.PropertyType = request.PropertyType;
            application.PropertyInfo.Location = request.Location;
            application.PropertyInfo.PropertyPrice = request.PropertyPrice;
            application.PropertyInfo.DownPayment = request.DownPayment;
            UpdateStatus(application);
            application.Recommendation = null;
            application.SelectedOfferId = null;
            return new ApplicationUpdateResult(Snapshot(application), validation);
        });
    }

    public ApplicationUpdateResult? SelectOffer(Guid id, Guid offerId)
    {
        return store.Execute(id, application =>
        {
            if (application.Status == ApplicationStatus.Submitted)
            {
                return new ApplicationUpdateResult(
                    null,
                    new ValidationResult(true, []),
                    "INVALID_SUBMISSION_STATE",
                    "Submitted applications cannot change their selected offer.");
            }

            var selectedOffer = application.Offers.SingleOrDefault(offer => offer.Id == offerId);
            if (application.Status != ApplicationStatus.OffersGenerated ||
                selectedOffer is null ||
                !selectedOffer.IsEligible)
            {
                return new ApplicationUpdateResult(
                    null,
                    new ValidationResult(true, []),
                    "OFFER_NOT_SELECTABLE",
                    "The offer is not eligible in the application's current offer set.");
            }

            application.SelectedOfferId = selectedOffer.Id;
            return new ApplicationUpdateResult(Snapshot(application), new ValidationResult(true, []));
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

    private static MortgageApplication Snapshot(MortgageApplication application) =>
        ApplicationStore.Snapshot(application);

    private static ApplicationUpdateResult? GetSubmittedStateError(MortgageApplication application)
    {
        return application.Status == ApplicationStatus.Submitted
            ? new ApplicationUpdateResult(
                null,
                new ValidationResult(true, []),
                "INVALID_SUBMISSION_STATE",
                "Submitted applications cannot be edited.")
            : null;
    }

    private static ApplicationUpdateResult InvalidUpdate(ValidationResult validation)
    {
        var incomplete = validation.Issues.Any(issue =>
            issue.Code.StartsWith("MISSING_", StringComparison.Ordinal));
        return new ApplicationUpdateResult(
            null,
            validation,
            incomplete ? "APPLICATION_INCOMPLETE" : "VALIDATION_FAILED",
            incomplete
                ? "Complete all required fields in this section."
                : "Section data failed validation.");
    }
}
