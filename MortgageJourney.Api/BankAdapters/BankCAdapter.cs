using MortgageJourney.Api.Services;

namespace MortgageJourney.Api.BankAdapters;

public sealed class BankCAdapter(
    IMortgageCalculationService calculationService,
    MockOfferSettings settings)
    : MockBankAdapter(calculationService, settings)
{
    public override string BankName => "Bank C (Simulated)";

    protected override decimal InterestMargin => 1.80m;

    protected override int MaximumLoanPeriodYears => 25;

    protected override decimal MinimumDownPaymentRatio => 0.15m;
}
