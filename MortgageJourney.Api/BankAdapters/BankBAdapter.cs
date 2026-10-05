using MortgageJourney.Api.Services;

namespace MortgageJourney.Api.BankAdapters;

public sealed class BankBAdapter(
    IMortgageCalculationService calculationService,
    MockOfferSettings settings)
    : MockBankAdapter(calculationService, settings)
{
    public override string BankName => "Bank B (Simulated)";

    protected override decimal InterestMargin => 1.45m;

    protected override int MaximumLoanPeriodYears => 30;

    protected override decimal MinimumDownPaymentRatio => 0.20m;
}
