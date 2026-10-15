using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed class MortgageScenarioStore
{
    private readonly Dictionary<Guid, MortgageScenario> _scenarios = new();
    private readonly object _syncRoot = new();

    public MortgageScenario Create(MortgageScenario scenario)
    {
        lock (_syncRoot)
        {
            var storedScenario = Snapshot(scenario);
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
