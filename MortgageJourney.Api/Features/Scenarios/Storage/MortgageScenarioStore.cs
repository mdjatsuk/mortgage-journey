using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed class MortgageScenarioStore
{
    private readonly Dictionary<Guid, MortgageScenario> _scenarios = new();
    private readonly object _syncRoot = new();

    public MortgageScenario Create(
        MortgageScenario scenario,
        byte[]? conversionTokenHash = null)
    {
        lock (_syncRoot)
        {
            var storedScenario = Snapshot(scenario);
            storedScenario.ConversionTokenHash = conversionTokenHash?.ToArray() ?? [];
            storedScenario.Id = Guid.NewGuid();
            while (_scenarios.ContainsKey(storedScenario.Id))
                storedScenario.Id = Guid.NewGuid();

            storedScenario.Offers = [];
            _scenarios[storedScenario.Id] = storedScenario;
            return Snapshot(storedScenario);
        }
    }

    public MortgageScenario? Get(Guid id)
    {
        lock (_syncRoot)
        {
            return _scenarios.TryGetValue(id, out var scenario)
                ? Snapshot(scenario)
                : null;
        }
    }

    public MortgageScenario? Update(Guid id, MortgageScenario scenario)
    {
        lock (_syncRoot)
        {
            if (!_scenarios.ContainsKey(id))
                return null;

            var updatedScenario = Snapshot(scenario);
            updatedScenario.Id = id;
            updatedScenario.ConversionTokenHash =
                _scenarios[id].ConversionTokenHash.ToArray();
            updatedScenario.IsConverted = _scenarios[id].IsConverted;
            updatedScenario.Offers = [];
            _scenarios[id] = updatedScenario;
            return Snapshot(updatedScenario);
        }
    }

    internal TResult? Execute<TResult>(Guid id, Func<MortgageScenario, TResult> action)
        where TResult : class
    {
        lock (_syncRoot)
        {
            if (!_scenarios.TryGetValue(id, out var scenario))
                return null;

            return action(scenario);
        }
    }

    internal ScenarioConversionAttempt<TResult> ExecuteConversion<TResult>(
        Guid id,
        byte[] conversionTokenHash,
        Func<MortgageScenario, TResult> convert,
        Func<TResult, bool> isSuccessful)
    {
        lock (_syncRoot)
        {
            if (!_scenarios.TryGetValue(id, out var scenario))
                return new ScenarioConversionAttempt<TResult>(ScenarioConversionState.NotFound);

            if (scenario.IsConverted)
                return new ScenarioConversionAttempt<TResult>(ScenarioConversionState.AlreadyConverted);

            if (!System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                    scenario.ConversionTokenHash,
                    conversionTokenHash))
            {
                return new ScenarioConversionAttempt<TResult>(ScenarioConversionState.InvalidToken);
            }

            var result = convert(scenario);
            if (!isSuccessful(result))
                return new ScenarioConversionAttempt<TResult>(
                    ScenarioConversionState.Completed,
                    result);

            scenario.IsConverted = true;
            return new ScenarioConversionAttempt<TResult>(
                ScenarioConversionState.Completed,
                result);
        }
    }

    internal static MortgageScenario Snapshot(MortgageScenario scenario) =>
        new()
        {
            Id = scenario.Id,
            PropertyPrice = scenario.PropertyPrice,
            DownPayment = scenario.DownPayment,
            LoanPeriodYears = scenario.LoanPeriodYears,
            MonthlyNetIncome = scenario.MonthlyNetIncome,
            ExistingLoanPayments = scenario.ExistingLoanPayments,
            OtherMonthlyIncome = scenario.OtherMonthlyIncome,
            ConversionTokenHash = scenario.ConversionTokenHash.ToArray(),
            IsConverted = scenario.IsConverted,
            Offers = scenario.Offers.Select(Snapshot).ToList()
        };

    private static MortgageOffer Snapshot(MortgageOffer offer) =>
        new()
        {
            Id = offer.Id,
            BankName = offer.BankName,
            PropertyPrice = offer.PropertyPrice,
            DownPayment = offer.DownPayment,
            LoanAmount = offer.LoanAmount,
            InterestMargin = offer.InterestMargin,
            ReferenceRate = offer.ReferenceRate,
            TotalInterestRate = offer.TotalInterestRate,
            LoanPeriodYears = offer.LoanPeriodYears,
            MonthlyPayment = offer.MonthlyPayment,
            TotalRepayment = offer.TotalRepayment,
            TotalInterestCost = offer.TotalInterestCost,
            IsEligible = offer.IsEligible,
            Conditions = Array.AsReadOnly(offer.Conditions.ToArray())
        };
}

internal enum ScenarioConversionState
{
    Completed,
    NotFound,
    InvalidToken,
    AlreadyConverted
}

internal sealed record ScenarioConversionAttempt<TResult>(
    ScenarioConversionState State,
    TResult? Result = default);
