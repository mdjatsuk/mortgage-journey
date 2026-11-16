using MortgageJourney.Api.BankAdapters;
using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;
using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class OfferServiceTests
{
    [Fact]
    public void GenerateOffers_ReturnsThreeOffersWithCorrectLoanAmountAndDifferentRules()
    {
        var (application, service, store) = CreateService(250000m, 40000m);

        var result = service.GenerateOffers(application.Id);

        Assert.NotNull(result);
        Assert.True(result.Validation.IsValid);
        Assert.Equal(3, result.Offers.Count);
        Assert.All(result.Offers, offer => Assert.Equal(210000m, offer.LoanAmount));

        var bankA = Assert.Single(result.Offers, offer => offer.BankName.StartsWith("Bank A"));
        var bankB = Assert.Single(result.Offers, offer => offer.BankName.StartsWith("Bank B"));
        var bankC = Assert.Single(result.Offers, offer => offer.BankName.StartsWith("Bank C"));

        Assert.Equal(1.60m, bankA.InterestMargin);
        Assert.Equal(1.45m, bankB.InterestMargin);
        Assert.Equal(1.80m, bankC.InterestMargin);
        Assert.Equal(30, bankA.LoanPeriodYears);
        Assert.Equal(30, bankB.LoanPeriodYears);
        Assert.Equal(30, bankC.LoanPeriodYears);
        Assert.True(bankA.IsEligible);
        Assert.False(bankB.IsEligible);
        Assert.True(bankC.IsEligible);
        var stored = store.Get(application.Id)!;
        Assert.Equal(ApplicationStatus.OffersGenerated, stored.Status);
        Assert.Equal(
            result.Offers.Select(offer => offer.Id),
            stored.Offers.Select(offer => offer.Id));
    }

    [Fact]
    public void GenerateOffers_IncompleteApplicationReturnsValidationAndDoesNotChangeStatus()
    {
        var store = new ApplicationStore();
        var application = store.Create("test-user");
        var service = new OfferService(
            store,
            new ValidationService(),
            CreateAdapters());

        var result = service.GenerateOffers(application.Id);

        Assert.NotNull(result);
        Assert.False(result.Validation.IsValid);
        Assert.Empty(result.Offers);
        var stored = store.Get(application.Id)!;
        Assert.Equal(ApplicationStatus.Draft, stored.Status);
        Assert.Empty(stored.Offers);
    }

    [Fact]
    public void GenerateOffers_UnknownApplicationReturnsNull()
    {
        var store = new ApplicationStore();
        var service = new OfferService(
            store,
            new ValidationService(),
            CreateAdapters());

        Assert.Null(service.GenerateOffers(Guid.NewGuid()));
    }

    [Fact]
    public async Task GenerateOffers_SerializesApplicationUpdatesWithOfferPersistence()
    {
        var store = new ApplicationStore();
        var application = CreateReadyApplication(store);
        using var adapterEntered = new ManualResetEventSlim();
        using var releaseAdapter = new ManualResetEventSlim();
        using var updateValidationEntered = new ManualResetEventSlim();
        using var updateStarted = new ManualResetEventSlim();

        var validationService = new SignalingValidationService(updateValidationEntered);
        var offerService = new OfferService(
            store,
            validationService,
            [new BlockingBankAdapter(adapterEntered, releaseAdapter)]);
        var applicationService = new ApplicationService(store, validationService);

        var generationTask = Task.Run(() => offerService.GenerateOffers(application.Id));
        try
        {
            Assert.True(adapterEntered.Wait(TimeSpan.FromSeconds(5)));

            var updateTask = Task.Run(() =>
            {
                updateStarted.Set();
                return applicationService.UpdatePropertyInfo(
                    application.Id,
                    new PropertyInfoRequest
                    {
                        PropertyType = "House",
                        Location = "Espoo",
                        PropertyPrice = 260000m,
                        DownPayment = 50000m
                    });
            });

            Assert.True(updateStarted.Wait(TimeSpan.FromSeconds(5)));
            Assert.False(updateValidationEntered.Wait(TimeSpan.FromMilliseconds(100)));

            releaseAdapter.Set();
            Assert.NotNull(await generationTask);
            Assert.NotNull(await updateTask);
        }
        finally
        {
            releaseAdapter.Set();
        }

        var stored = store.Get(application.Id)!;
        Assert.Equal(260000m, stored.PropertyInfo.PropertyPrice);
        Assert.Empty(stored.Offers);
        Assert.Equal(ApplicationStatus.ReadyForOffers, stored.Status);
    }

    private static (
        MortgageApplication Application,
        OfferService Service,
        ApplicationStore Store) CreateService(
        decimal propertyPrice,
        decimal downPayment)
    {
        var store = new ApplicationStore();
        var application = CreateReadyApplication(store, propertyPrice, downPayment);
        return (
            application,
            new OfferService(store, new ValidationService(), CreateAdapters()),
            store);
    }

    private static MortgageApplication CreateReadyApplication(
        ApplicationStore store,
        decimal propertyPrice = 250000m,
        decimal downPayment = 40000m)
    {
        var application = store.Create("test-user");
        store.Execute(application.Id, stored =>
        {
            stored.PersonalInfo.FirstName = "Alex";
            stored.PersonalInfo.LastName = "Morgan";
            stored.PersonalInfo.BirthDate = new DateOnly(1990, 1, 15);
            stored.PersonalInfo.Email = "alex@example.com";
            stored.PersonalInfo.Phone = "+358401234567";
            stored.PersonalInfo.MaritalStatus = "Single";
            stored.EmploymentInfo.EmploymentType = "Employed";
            stored.EmploymentInfo.MonthlyNetIncome = 3500m;
            stored.FinancialInfo.ExistingLoanPayments = 0m;
            stored.PropertyInfo.PropertyType = "Apartment";
            stored.PropertyInfo.Location = "Helsinki";
            stored.PropertyInfo.PropertyPrice = propertyPrice;
            stored.PropertyInfo.DownPayment = downPayment;
            return new object();
        });

        return store.Get(application.Id)!;
    }

    private static IEnumerable<IBankAdapter> CreateAdapters()
    {
        var calculationService = new MortgageCalculationService();
        var settings = new MockOfferSettings { ReferenceRate = 3.5m };
        return
        [
            new BankAAdapter(calculationService, settings),
            new BankBAdapter(calculationService, settings),
            new BankCAdapter(calculationService, settings)
        ];
    }

    private sealed class BlockingBankAdapter(
        ManualResetEventSlim entered,
        ManualResetEventSlim release) : IBankAdapter
    {
        public string BankName => "Blocking test bank";

        public MortgageOffer GenerateOffer(
            MortgageApplication application,
            int? loanPeriodYearsOverride = null)
        {
            entered.Set();
            if (!release.Wait(TimeSpan.FromSeconds(5)))
                throw new TimeoutException("Test did not release the mock bank adapter.");

            return new MortgageOffer
            {
                BankName = BankName,
                PropertyPrice = application.PropertyInfo.PropertyPrice!.Value,
                DownPayment = application.PropertyInfo.DownPayment!.Value,
                LoanAmount = application.PropertyInfo.PropertyPrice.Value -
                    application.PropertyInfo.DownPayment.Value,
                InterestMargin = 0m,
                ReferenceRate = 0m,
                TotalInterestRate = 0m,
                LoanPeriodYears = 1,
                MonthlyPayment = 1m,
                TotalRepayment = 12m,
                TotalInterestCost = 0m,
                IsEligible = true
            };
        }
    }

    private sealed class SignalingValidationService(
        ManualResetEventSlim updateValidationEntered) : IValidationService
    {
        private readonly ValidationService _inner = new();

        public ValidationResult Validate(MortgageApplication application) =>
            _inner.Validate(application);

        public IReadOnlyList<string> GetMissingFields(MortgageApplication application) =>
            _inner.GetMissingFields(application);

        public ValidationResult ValidatePersonalInfo(PersonalInfoRequest request) =>
            _inner.ValidatePersonalInfo(request);

        public ValidationResult ValidateEmploymentInfo(EmploymentInfoRequest request) =>
            _inner.ValidateEmploymentInfo(request);

        public ValidationResult ValidateFinancialInfo(FinancialInfoRequest request) =>
            _inner.ValidateFinancialInfo(request);

        public ValidationResult ValidatePropertyInfo(PropertyInfoRequest request)
        {
            updateValidationEntered.Set();
            return _inner.ValidatePropertyInfo(request);
        }
    }
}
