using MortgageJourney.Api.BankAdapters;
using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;
using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class ApplicationSubmissionServiceTests
{
    [Fact]
    public void Submit_RequiresCompleteApplication()
    {
        var store = new ApplicationStore();
        var application = store.Create("test-user");
        var service = new ApplicationSubmissionService(store, new ValidationService());

        var result = service.Submit(application.Id);

        Assert.NotNull(result);
        Assert.Null(result.Confirmation);
        Assert.Equal("APPLICATION_INCOMPLETE", result.ErrorCode);
        Assert.NotEmpty(result.Issues);
        Assert.Equal(ApplicationStatus.Draft, application.Status);
    }

    [Fact]
    public void Submit_RequiresGeneratedOffers()
    {
        var (application, store) = CreateCompleteApplication();
        var service = new ApplicationSubmissionService(store, new ValidationService());

        var result = service.Submit(application.Id);

        Assert.NotNull(result);
        Assert.Equal("OFFERS_UNAVAILABLE", result.ErrorCode);
        Assert.Equal(ApplicationStatus.ReadyForOffers, application.Status);
    }

    [Fact]
    public void Submit_RequiresRecommendationForAnEligibleCurrentOffer()
    {
        var (application, store) = CreateCompleteApplication();
        GenerateOffers(application, store);
        var service = new ApplicationSubmissionService(store, new ValidationService());

        var result = service.Submit(application.Id);

        Assert.NotNull(result);
        Assert.Equal("INVALID_SUBMISSION_STATE", result.ErrorCode);
        Assert.Equal(ApplicationStatus.OffersGenerated, store.Get(application.Id)!.Status);
    }

    [Fact]
    public void Submit_MarksApplicationSubmittedAndReturnsConfirmation()
    {
        var (application, store) = CreateCompleteApplication();
        GenerateOffers(application, store);
        var recommendationService = new RecommendationService(store);
        Assert.NotNull(recommendationService.GetRecommendation(application.Id)?.Recommendation);
        var service = new ApplicationSubmissionService(store, new ValidationService());

        var result = service.Submit(application.Id);

        var confirmation = Assert.IsType<ApplicationSubmissionConfirmation>(result!.Confirmation);
        var stored = store.Get(application.Id)!;
        Assert.Equal(application.Id, confirmation.ApplicationId);
        Assert.Equal(ApplicationStatus.Submitted, confirmation.Status);
        Assert.Equal(ApplicationStatus.Submitted, stored.Status);
        Assert.Equal(
            "review",
            new ApplicationProgressService(new ValidationService())
                .GetCurrentStep(stored));
        Assert.NotEqual(default, confirmation.SubmittedAt);
        Assert.Null(result.ErrorCode);
    }

    [Fact]
    public void Submit_RejectsResubmission()
    {
        var (application, store) = CreateCompleteApplication();
        GenerateOffers(application, store);
        _ = new RecommendationService(store).GetRecommendation(application.Id);
        var service = new ApplicationSubmissionService(store, new ValidationService());

        Assert.NotNull(service.Submit(application.Id)?.Confirmation);
        var result = service.Submit(application.Id);

        Assert.Equal("INVALID_SUBMISSION_STATE", result?.ErrorCode);
    }

    private static (MortgageApplication Application, ApplicationStore Store) CreateCompleteApplication()
    {
        var store = new ApplicationStore();
        var applicationService = new ApplicationService(store, new ValidationService());
        var application = new SampleApplicationService(applicationService)
            .CreateSampleApplication("test-user");
        return (application, store);
    }

    private static void GenerateOffers(MortgageApplication application, ApplicationStore store)
    {
        var calculationService = new MortgageCalculationService();
        var settings = new MockOfferSettings();
        var adapters = new IBankAdapter[]
        {
            new BankAAdapter(calculationService, settings),
            new BankBAdapter(calculationService, settings),
            new BankCAdapter(calculationService, settings)
        };
        var offerService = new OfferService(store, new ValidationService(), adapters);

        Assert.NotNull(offerService.GenerateOffers(application.Id));
    }
}
