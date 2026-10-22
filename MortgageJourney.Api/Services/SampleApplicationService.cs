using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed class SampleApplicationService(IApplicationService applicationService)
    : ISampleApplicationService
{
    public MortgageApplication CreateSampleApplication(string ownerUserId)
    {
        var application = applicationService.CreateApplication(ownerUserId);

        var personalResult = applicationService.UpdatePersonalInfo(application.Id, new PersonalInfoRequest
        {
            FirstName = "Mark",
            LastName = "Test",
            BirthDate = new DateOnly(2003, 5, 10),
            Email = "mark@example.com",
            Phone = "55512345",
            MaritalStatus = "single",
            Dependants = 0
        });
        EnsureUpdateSucceeded(personalResult);

        var employmentResult = applicationService.UpdateEmploymentInfo(
            application.Id,
            new EmploymentInfoRequest
            {
                EmploymentType = "Employed",
                MonthlyNetIncome = 2500m,
                OtherMonthlyIncome = 0m
            });
        EnsureUpdateSucceeded(employmentResult);

        var financialResult = applicationService.UpdateFinancialInfo(
            application.Id,
            new FinancialInfoRequest
            {
                ExistingLoanPayments = 180m,
                CreditCardLimits = 0m
            });
        EnsureUpdateSucceeded(financialResult);

        var propertyResult = applicationService.UpdatePropertyInfo(
            application.Id,
            new PropertyInfoRequest
            {
                PropertyType = "Apartment",
                Location = "Tallinn",
                PropertyPrice = 170000m,
                DownPayment = 30000m
            });
        EnsureUpdateSucceeded(propertyResult);

        return applicationService.GetApplication(application.Id)
            ?? throw new InvalidOperationException("The completed sample application could not be retrieved.");
    }

    private static void EnsureUpdateSucceeded(ApplicationUpdateResult? result)
    {
        if (result?.Application is null)
        {
            var details = result?.Validation.Issues
                .Select(issue => $"{issue.Code}: {issue.Message}");
            throw new InvalidOperationException(
                $"The configured sample application could not be completed. {string.Join("; ", details ?? [])}");
        }
    }
}
