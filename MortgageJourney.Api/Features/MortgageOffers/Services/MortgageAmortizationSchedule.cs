using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

/// <summary>
/// Deterministic, illustrative year-end mortgage balances assuming the offer's
/// annual interest rate remains unchanged. Not an Euribor forecast.
/// </summary>
public static class MortgageAmortizationSchedule
{
    public sealed record YearPoint(
        int Year,
        decimal RemainingPrincipal,
        decimal CumulativeInterest,
        decimal CumulativePrincipal);

    public sealed record Schedule(
        Guid OfferId,
        decimal AssumedAnnualInterestRatePercent,
        decimal InitialPrincipal,
        decimal EstimatedTotalInterest,
        IReadOnlyList<YearPoint> Years,
        string Disclaimer);

    public static Schedule Create(MortgageOffer offer)
    {
        var points = new List<YearPoint>
        {
            new(0, offer.LoanAmount, 0m, 0m)
        };
        var balance = offer.LoanAmount;
        var cumulativeInterest = 0m;
        var months = checked(offer.LoanPeriodYears * 12);
        var monthlyRate = offer.TotalInterestRate / 1200m;
        for (var month = 1; month <= months; month++)
        {
            var interest = balance * monthlyRate;
            var payment = month == months
                ? decimal.Round(balance + interest, 2, MidpointRounding.AwayFromZero)
                : offer.MonthlyPayment;
            var principal = Math.Min(balance, payment - interest);
            balance = Math.Max(0m, balance - principal);
            cumulativeInterest += interest;
            if (month % 12 == 0)
                points.Add(new YearPoint(
                    month / 12,
                    decimal.Round(balance, 2, MidpointRounding.AwayFromZero),
                    decimal.Round(cumulativeInterest, 2, MidpointRounding.AwayFromZero),
                    decimal.Round(offer.LoanAmount - balance, 2, MidpointRounding.AwayFromZero)));
        }

        return new Schedule(
            offer.Id,
            offer.TotalInterestRate,
            offer.LoanAmount,
            offer.TotalInterestCost,
            points,
            "Simulated amortization assuming an unchanged reference rate and margin; not a live Euribor forecast. Fees and other costs excluded.");
    }
}
