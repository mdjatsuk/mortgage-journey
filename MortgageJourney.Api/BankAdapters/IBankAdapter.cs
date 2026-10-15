using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.BankAdapters;

public interface IBankAdapter
{
    string BankName { get; }

    MortgageOffer GenerateOffer(
        MortgageApplication application,
        int? loanPeriodYearsOverride = null);

    MortgageOffer GenerateOffer(MortgageScenario scenario) =>
        throw new NotSupportedException(
            "This bank adapter does not support guest mortgage scenarios.");
}
