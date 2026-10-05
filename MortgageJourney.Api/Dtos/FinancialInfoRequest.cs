using System.ComponentModel.DataAnnotations;

namespace MortgageJourney.Api.Dtos;

public class FinancialInfoRequest
{
    [Range(0, 100000)]
    public decimal? ExistingLoanPayments { get; set; }

    [Range(0, 100000)]
    public decimal? CreditCardLimits { get; set; }
}