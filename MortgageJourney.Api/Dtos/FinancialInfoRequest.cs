namespace MortgageJourney.Api.Dtos;

public class FinancialInfoRequest
{
    public decimal? ExistingLoanPayments { get; set; }

    public decimal? CreditCardLimits { get; set; }
}