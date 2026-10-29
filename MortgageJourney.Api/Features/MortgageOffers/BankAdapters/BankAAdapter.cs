using MortgageJourney.Api.Services;

namespace MortgageJourney.Api.BankAdapters;

public sealed class BankAAdapter(
    IMortgageCalculationService calculationService,
    MockOfferSettings settings)
    : MockBankAdapter(calculationService, settings)
{
    public override string BankName => "Bank A (Simulated)";

    protected override decimal InterestMargin => 1.60m;

    protected override int MaximumLoanPeriodYears => 30;

    protected override decimal MinimumDownPaymentRatio => 0.15m;
}
