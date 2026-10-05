namespace MortgageJourney.Api.Models;

public sealed class MortgageOffer
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public required string BankName { get; init; }

    public decimal PropertyPrice { get; init; }

    public decimal DownPayment { get; init; }

    public decimal LoanAmount { get; init; }

    public decimal InterestMargin { get; init; }

    public decimal ReferenceRate { get; init; }

    public decimal TotalInterestRate { get; init; }

    public int LoanPeriodYears { get; init; }

    public decimal MonthlyPayment { get; init; }

    public decimal TotalRepayment { get; init; }

    public decimal TotalInterestCost { get; init; }

    public bool IsEligible { get; init; }

    public IReadOnlyList<string> Conditions { get; init; } = [];
}
