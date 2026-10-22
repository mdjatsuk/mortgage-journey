using MortgageJourney.Api.Models;
using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class SampleApplicationServiceTests
{
    [Fact]
    public void CreateSampleApplication_PersistsValidApplicationWithoutGeneratingOffers()
    {
        var store = new ApplicationStore();
        var applicationService = new ApplicationService(store, new ValidationService());
        var sampleApplicationService = new SampleApplicationService(applicationService);

        var created = sampleApplicationService.CreateSampleApplication("test-user");

        Assert.NotEqual(Guid.Empty, created.Id);
        Assert.Equal("test-user", created.OwnerUserId);
        var stored = Assert.IsType<MortgageApplication>(store.Get(created.Id));
        Assert.NotSame(created, stored);
        Assert.Equal("Mark", created.PersonalInfo.FirstName);
        Assert.Equal("Test", created.PersonalInfo.LastName);
        Assert.Equal(new DateOnly(2003, 5, 10), created.PersonalInfo.BirthDate);
        Assert.Equal("mark@example.com", created.PersonalInfo.Email);
        Assert.Equal("55512345", created.PersonalInfo.Phone);
        Assert.Equal("single", created.PersonalInfo.MaritalStatus);
        Assert.Equal(0, created.PersonalInfo.Dependants);
        Assert.Equal("Employed", created.EmploymentInfo.EmploymentType);
        Assert.Equal(2500m, created.EmploymentInfo.MonthlyNetIncome);
        Assert.Equal(0m, created.EmploymentInfo.OtherMonthlyIncome);
        Assert.Equal(180m, created.FinancialInfo.ExistingLoanPayments);
        Assert.Equal(0m, created.FinancialInfo.CreditCardLimits);
        Assert.Equal("Apartment", created.PropertyInfo.PropertyType);
        Assert.Equal("Tallinn", created.PropertyInfo.Location);
        Assert.Equal(170000m, created.PropertyInfo.PropertyPrice);
        Assert.Equal(30000m, created.PropertyInfo.DownPayment);
        Assert.Equal(
            "offers",
            new ApplicationProgressService(new ValidationService()).GetCurrentStep(created));
        Assert.Equal(ApplicationStatus.ReadyForOffers, created.Status);
        Assert.Empty(created.Offers);
        Assert.Null(created.Recommendation);
        Assert.True(new ValidationService().Validate(created).IsValid);
    }
}
