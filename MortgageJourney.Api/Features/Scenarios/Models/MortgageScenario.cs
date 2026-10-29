namespace MortgageJourney.Api.Models;

public sealed class MortgageScenario
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public decimal? PropertyPrice { get; set; }

    public decimal? DownPayment { get; set; }

    public int? LoanPeriodYears { get; set; }

    public decimal? MonthlyNetIncome { get; set; }

    public decimal? ExistingLoanPayments { get; set; }

    public decimal? OtherMonthlyIncome { get; set; }

    public byte[] ConversionTokenHash { get; set; } = [];

    public bool IsConverted { get; set; }

    public List<MortgageOffer> Offers { get; set; } = [];
}
