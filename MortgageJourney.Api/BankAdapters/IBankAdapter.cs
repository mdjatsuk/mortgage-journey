using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.BankAdapters;

public interface IBankAdapter
{
    string BankName { get; }

    MortgageOffer GenerateOffer(
        MortgageApplication application,
        int? loanPeriodYearsOverride = null);
}
