using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class ValidationServiceTests
{
    private readonly ValidationService _service = new();

    [Fact]
    public void ValidatePersonalInfo_EnforcesEmailAndDependantRulesForServiceCallers()
    {
        var result = _service.ValidatePersonalInfo(new PersonalInfoRequest
        {
            FirstName = "Taylor",
            LastName = "Example",
            BirthDate = new DateOnly(1990, 1, 1),
            Email = "not-an-email",
            Phone = "555123",
            MaritalStatus = "single",
            Dependants = 21
        });

        Assert.Contains(result.Issues, issue => issue.Code == "INVALID_EMAIL");
        Assert.Contains(result.Issues, issue => issue.Code == "INVALID_DEPENDANTS");
    }

    [Fact]
    public void ValidateEmploymentInfo_EnforcesOptionalOtherIncomeRange()
    {
        var result = _service.ValidateEmploymentInfo(new EmploymentInfoRequest
        {
            EmploymentType = "Employed",
            MonthlyNetIncome = 2500m,
            OtherMonthlyIncome = 100001m
        });

        Assert.Contains(result.Issues, issue => issue.Code == "INVALID_OTHER_MONTHLY_INCOME");
    }

    [Fact]
    public void ValidatePropertyInfo_RequiresLocationAndPropertyTypeForServiceCallers()
    {
        var result = _service.ValidatePropertyInfo(new PropertyInfoRequest
        {
            PropertyType = " ",
            Location = null,
            PropertyPrice = 170000m,
            DownPayment = 30000m
        });

        Assert.Contains(result.Issues, issue => issue.Code == "MISSING_PROPERTY_TYPE");
        Assert.Contains(result.Issues, issue => issue.Code == "MISSING_PROPERTY_LOCATION");
    }

    [Fact]
    public void UpdatePersonalInfo_InvalidValueIsRejectedWithoutChangingStoredData()
    {
        var store = new ApplicationStore();
        var service = new ApplicationService(store, _service);
        var application = service.CreateApplication("test-user");
        var validRequest = new PersonalInfoRequest
        {
            FirstName = "Taylor",
            LastName = "Example",
            BirthDate = new DateOnly(1990, 1, 1),
            Email = "taylor@example.com",
            Phone = "555123",
            MaritalStatus = "single",
            Dependants = 0
        };
        Assert.NotNull(service.UpdatePersonalInfo(application.Id, validRequest)?.Application);

        var invalidResult = service.UpdatePersonalInfo(
            application.Id,
            new PersonalInfoRequest
            {
                FirstName = "Changed",
                LastName = "Example",
                BirthDate = new DateOnly(1990, 1, 1),
                Email = "bad-email",
                Phone = "555123",
                MaritalStatus = "single",
                Dependants = 0
            });

        Assert.Null(invalidResult!.Application);
        Assert.Equal("VALIDATION_FAILED", invalidResult.ErrorCode);
        var stored = store.Get(application.Id)!;
        Assert.Equal("Taylor", stored.PersonalInfo.FirstName);
        Assert.Equal("taylor@example.com", stored.PersonalInfo.Email);
    }
}
