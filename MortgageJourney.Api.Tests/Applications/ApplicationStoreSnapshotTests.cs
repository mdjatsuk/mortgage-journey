using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class ApplicationStoreSnapshotTests
{
    [Fact]
    public void CreateAndGet_ReturnDetachedApplicationValues()
    {
        var store = new ApplicationStore();
        var created = store.Create("test-user");
        created.PersonalInfo.FirstName = "Outside";

        var fetched = Assert.IsType<Models.MortgageApplication>(store.Get(created.Id));
        Assert.NotSame(created, fetched);
        Assert.Null(fetched.PersonalInfo.FirstName);

        fetched.PersonalInfo.LastName = "Also outside";
        Assert.Null(store.Get(created.Id)!.PersonalInfo.LastName);
    }

    [Fact]
    public void ApplicationUpdateResult_DoesNotExposeStoredNestedState()
    {
        var store = new ApplicationStore();
        var validation = new ValidationService();
        var service = new ApplicationService(store, validation);
        var application = service.CreateApplication("test-user");
        var result = service.UpdatePersonalInfo(application.Id, new PersonalInfoRequest
        {
            FirstName = "Taylor",
            LastName = "Example",
            BirthDate = new DateOnly(1990, 1, 1),
            Email = "taylor@example.com",
            Phone = "555123",
            MaritalStatus = "single",
            Dependants = 0
        });

        var returned = Assert.IsType<Models.MortgageApplication>(result!.Application);
        returned.PersonalInfo.FirstName = "Mutated response";

        Assert.Equal("Taylor", store.Get(application.Id)!.PersonalInfo.FirstName);
    }
}
