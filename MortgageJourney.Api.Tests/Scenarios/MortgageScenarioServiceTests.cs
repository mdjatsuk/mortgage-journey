using MortgageJourney.Api.BankAdapters;
using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;
using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class MortgageScenarioServiceTests
{
    [Fact]
    public void CreateScenario_StoresAndRetrievesAnIndependentScenario()
    {
        var (service, scenarioStore, applicationStore, _) = CreateService();
        var application = applicationStore.Create("test-user");

        var created = service.CreateScenario(ValidRequest());

        Assert.NotNull(created.Scenario);
        Assert.True(created.Validation.IsValid);
        Assert.NotEqual(Guid.Empty, created.Scenario.Id);
        Assert.Equal(ValidRequest().PropertyPrice, created.Scenario.PropertyPrice);
        Assert.Empty(created.Scenario.Offers);
        Assert.Null(applicationStore.Get(created.Scenario.Id));
        Assert.NotNull(scenarioStore.Get(created.Scenario.Id));
        Assert.Equal(application.Id, applicationStore.Get(application.Id)!.Id);
    }

    [Fact]
    public void CreateScenario_InvalidInputReturnsValidationErrorsWithoutStoring()
    {
        var (service, _, _, _) = CreateService();

        var result = service.CreateScenario(ValidRequest() with
        {
            PropertyPrice = 0m
        });

        Assert.Null(result.Scenario);
        Assert.Equal("VALIDATION_FAILED", result.ErrorCode);
        Assert.Contains(result.Validation.Issues, issue => issue.Code == "INVALID_PROPERTY_PRICE");
    }

    [Fact]
    public void CreateScenario_MissingInputUsesIncompleteScenarioError()
    {
        var (service, _, _, _) = CreateService();

        var result = service.CreateScenario(new MortgageScenarioRequest());

        Assert.Null(result.Scenario);
        Assert.Equal("SCENARIO_INCOMPLETE", result.ErrorCode);
    }

    [Fact]
    public void UpdateScenario_ChangesInputsAndInvalidatesPreviousOffers()
    {
        var (service, _, _, _) = CreateService();
        var scenario = service.CreateScenario(ValidRequest()).Scenario!;
        Assert.NotNull(service.GenerateOffers(scenario.Id));
        Assert.Equal(3, service.GetScenario(scenario.Id)!.Offers.Count);

        var updated = service.UpdateScenario(
            scenario.Id,
            ValidRequest() with { PropertyPrice = 300000m, DownPayment = 50000m });

        Assert.NotNull(updated);
        Assert.True(updated.Validation.IsValid);
        Assert.Equal(300000m, updated.Scenario!.PropertyPrice);
        Assert.Equal(50000m, updated.Scenario.DownPayment);
        Assert.Empty(updated.Scenario.Offers);
        Assert.Empty(service.GetScenario(scenario.Id)!.Offers);
    }

    [Fact]
    public void UpdateScenario_InvalidInputDoesNotChangeStoredScenario()
    {
        var (service, _, _, _) = CreateService();
        var scenario = service.CreateScenario(ValidRequest()).Scenario!;

        var result = service.UpdateScenario(
            scenario.Id,
            ValidRequest() with { DownPayment = 250000m });

        Assert.NotNull(result);
        Assert.Null(result.Scenario);
        Assert.Equal("VALIDATION_FAILED", result.ErrorCode);
        Assert.Equal(ValidRequest().PropertyPrice, service.GetScenario(scenario.Id)!.PropertyPrice);
    }

    [Fact]
    public void GetScenario_UnknownIdReturnsNull()
    {
        var (service, _, _, _) = CreateService();

        Assert.Null(service.GetScenario(Guid.NewGuid()));
        Assert.Null(service.UpdateScenario(Guid.NewGuid(), ValidRequest()));
        Assert.Null(service.GenerateOffers(Guid.NewGuid()));
    }

    [Fact]
    public void GetScenario_ReturnsSnapshotWithoutLeakingStoredOffers()
    {
        var (service, _, _, _) = CreateService();
        var scenario = service.CreateScenario(ValidRequest()).Scenario!;
        service.GenerateOffers(scenario.Id);
        var snapshot = service.GetScenario(scenario.Id)!;

        snapshot.PropertyPrice = 1m;
        snapshot.Offers.Clear();

        var stored = service.GetScenario(scenario.Id)!;
        Assert.Equal(ValidRequest().PropertyPrice, stored.PropertyPrice);
        Assert.Equal(3, stored.Offers.Count);
        Assert.Throws<NotSupportedException>(() =>
            ((IList<string>)stored.Offers[0].Conditions).Add("changed"));
    }

    [Fact]
    public void GenerateOffers_UsesDeterministicConfiguredBankTerms()
    {
        var (service, _, _, _) = CreateService();
        var scenario = service.CreateScenario(
            ValidRequest() with { LoanPeriodYears = 20 }).Scenario!;

        var first = service.GenerateOffers(scenario.Id)!;
        var second = service.GenerateOffers(scenario.Id)!;

        Assert.True(first.Validation.IsValid);
        Assert.Equal(3, first.Offers.Count);
        Assert.Equal(first.Offers.Count, second.Offers.Count);
        Assert.Equal(
            first.Offers.Select(OfferValues),
            second.Offers.Select(OfferValues));
        Assert.All(first.Offers, offer =>
        {
            Assert.Equal(200000m, offer.LoanAmount);
            Assert.Equal(20, offer.LoanPeriodYears);
        });
        Assert.Equal(first.Offers.Select(OfferValues), service.GetScenario(scenario.Id)!
            .Offers.Select(OfferValues));
    }

    [Fact]
    public void GenerateOffers_InvalidStoredScenarioReturnsValidationError()
    {
        var (_, _, _, adapters) = CreateService();
        var invalidStore = new MortgageScenarioStore();
        var stored = invalidStore.Create(new MortgageScenario
        {
            PropertyPrice = 0m,
            DownPayment = 0m,
            LoanPeriodYears = 20,
            MonthlyNetIncome = 3000m,
            ExistingLoanPayments = 0m
        });
        var invalidService = new MortgageScenarioService(
            invalidStore,
            new ScenarioValidationService(),
            adapters,
            CreateAffordabilityService());

        var result = invalidService.GenerateOffers(stored.Id);

        Assert.NotNull(result);
        Assert.Equal("VALIDATION_FAILED", result.ErrorCode);
        Assert.False(result.Validation.IsValid);
        Assert.Empty(result.Offers);
    }

    [Fact]
    public void ScenarioAndApplicationOfferPathsRemainCompatible()
    {
        var (service, _, _, adapters) = CreateService();
        var scenario = service.CreateScenario(
            ValidRequest() with { LoanPeriodYears = 25 }).Scenario!;
        var scenarioOffers = service.GenerateOffers(scenario.Id)!.Offers;
        var application = new MortgageApplication();
        application.PropertyInfo.PropertyPrice = ValidRequest().PropertyPrice;
        application.PropertyInfo.DownPayment = ValidRequest().DownPayment;

        for (var index = 0; index < adapters.Length; index++)
        {
            var scenarioOffer = scenarioOffers[index];
            var applicationOffer = adapters[index].GenerateOffer(application, 25);
            Assert.Equal(OfferValues(applicationOffer), OfferValues(scenarioOffer));
        }

        var defaults = adapters.Select(adapter => adapter.GenerateOffer(application)).ToArray();
        Assert.Equal([30, 30, 25], defaults.Select(offer => offer.LoanPeriodYears));
    }

    [Fact]
    public async Task GenerateOffersAndUpdate_AreSerializedSoOlderOffersCannotReplaceNewInputs()
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var store = new MortgageScenarioStore();
        var adapter = new BlockingScenarioBankAdapter(entered, release);
        var service = new MortgageScenarioService(
            store,
            new ScenarioValidationService(),
            [adapter],
            CreateAffordabilityService());
        var scenario = service.CreateScenario(ValidRequest()).Scenario!;

        var generating = Task.Run(() => service.GenerateOffers(scenario.Id));
        Assert.True(entered.Wait(TimeSpan.FromSeconds(5)));
        var updating = Task.Run(() => service.UpdateScenario(
            scenario.Id,
            ValidRequest() with { PropertyPrice = 300000m, DownPayment = 50000m }));

        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100));
            Assert.False(updating.IsCompleted);
        }
        finally
        {
            release.Set();
        }

        await Task.WhenAll(generating, updating);
        var final = service.GetScenario(scenario.Id)!;
        Assert.Equal(300000m, final.PropertyPrice);
        Assert.Equal(50000m, final.DownPayment);
        Assert.Empty(final.Offers);
    }

    private static (MortgageScenarioService Service, MortgageScenarioStore ScenarioStore,
        ApplicationStore ApplicationStore, IBankAdapter[] Adapters) CreateService()
    {
        var scenarioStore = new MortgageScenarioStore();
        var applicationStore = new ApplicationStore();
        var calculationService = new MortgageCalculationService();
        var settings = new MockOfferSettings { ReferenceRate = 3.5m };
        IBankAdapter[] adapters =
        [
            new BankAAdapter(calculationService, settings),
            new BankBAdapter(calculationService, settings),
            new BankCAdapter(calculationService, settings)
        ];

        return (
            new MortgageScenarioService(
                scenarioStore,
                new ScenarioValidationService(),
                adapters,
                CreateAffordabilityService()),
            scenarioStore,
            applicationStore,
            adapters);
    }

    private static MortgageScenarioRequest ValidRequest() =>
        new()
        {
            PropertyPrice = 250000m,
            DownPayment = 50000m,
            LoanPeriodYears = 25,
            MonthlyNetIncome = 3500m,
            ExistingLoanPayments = 200m,
            OtherMonthlyIncome = 0m
        };

    private static MortgageAffordabilityService CreateAffordabilityService() =>
        new(new MortgageCalculationService(), new ScenarioValidationService());

    private static (string BankName, decimal PropertyPrice, decimal DownPayment,
        decimal LoanAmount, decimal TotalInterestRate, int LoanPeriodYears,
        decimal MonthlyPayment, decimal TotalRepayment, decimal TotalInterestCost,
        bool IsEligible, string Conditions) OfferValues(MortgageOffer offer) =>
        (
            offer.BankName,
            offer.PropertyPrice,
            offer.DownPayment,
            offer.LoanAmount,
            offer.TotalInterestRate,
            offer.LoanPeriodYears,
            offer.MonthlyPayment,
            offer.TotalRepayment,
            offer.TotalInterestCost,
            offer.IsEligible,
            string.Join("|", offer.Conditions));

    private sealed class BlockingScenarioBankAdapter(
        ManualResetEventSlim entered,
        ManualResetEventSlim release) : IBankAdapter
    {
        public string BankName => "Blocking test bank";

        public MortgageOffer GenerateOffer(MortgageApplication application, int? loanPeriodYearsOverride) =>
            throw new NotSupportedException();

        public MortgageOffer GenerateOffer(MortgageScenario scenario)
        {
            entered.Set();
            if (!release.Wait(TimeSpan.FromSeconds(5)))
                throw new TimeoutException("Test did not release the mock bank adapter.");

            return new MortgageOffer
            {
                BankName = BankName,
                PropertyPrice = scenario.PropertyPrice!.Value,
                DownPayment = scenario.DownPayment!.Value,
                LoanAmount = scenario.PropertyPrice.Value - scenario.DownPayment.Value,
                InterestMargin = 0m,
                ReferenceRate = 0m,
                TotalInterestRate = 0m,
                LoanPeriodYears = scenario.LoanPeriodYears!.Value,
                MonthlyPayment = 1m,
                TotalRepayment = 12m,
                TotalInterestCost = 0m,
                IsEligible = true
            };
        }
    }
}
