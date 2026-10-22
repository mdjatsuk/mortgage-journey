using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed class RecommendationService(ApplicationStore store) : IRecommendationService
{
    private const decimal InterestRateWeight = 0.40m;
    private const decimal MonthlyPaymentWeight = 0.30m;
    private const decimal TotalRepaymentWeight = 0.30m;

    public RecommendationResult? GetRecommendation(Guid applicationId)
    {
        return store.Execute(applicationId, application =>
        {
            if (application.Status == ApplicationStatus.Submitted &&
                application.Recommendation is not null)
            {
                return new RecommendationResult(
                    ApplicationStore.Snapshot(application.Recommendation),
                    null,
                    null);
            }

            if (application.Status == ApplicationStatus.Submitted)
            {
                return new RecommendationResult(
                    null,
                    "INVALID_SUBMISSION_STATE",
                    "A recommendation cannot be generated after submission.");
            }

            if (application.Offers.Count == 0)
            {
                return new RecommendationResult(
                    null,
                    "OFFERS_UNAVAILABLE",
                    "Generate offers before requesting a recommendation.");
            }

            var eligibleOffers = application.Offers
                .Where(offer => offer.IsEligible)
                .ToArray();
            if (eligibleOffers.Length == 0)
            {
                application.Recommendation = null;
                return new RecommendationResult(
                    null,
                    "NO_ELIGIBLE_OFFERS",
                    "No eligible offers are available for recommendation.");
            }

            var lowestRate = eligibleOffers.Min(offer => offer.TotalInterestRate);
            var lowestPayment = eligibleOffers.Min(offer => offer.MonthlyPayment);
            var lowestRepayment = eligibleOffers.Min(offer => offer.TotalRepayment);

            var ranked = eligibleOffers
                .Select(offer => new
                {
                    Offer = offer,
                    Score = CalculateScore(
                        offer,
                        lowestRate,
                        lowestPayment,
                        lowestRepayment)
                })
                .OrderByDescending(item => item.Score)
                .ThenBy(item => item.Offer.BankName, StringComparer.Ordinal)
                .ThenBy(item => item.Offer.Id)
                .First();

            var winner = ranked.Offer;
            var reasonCodes = new List<string>();
            if (winner.MonthlyPayment == lowestPayment)
                reasonCodes.Add("LOWEST_MONTHLY_PAYMENT");
            if (winner.TotalInterestCost ==
                eligibleOffers.Min(offer => offer.TotalInterestCost))
            {
                reasonCodes.Add("LOWEST_TOTAL_COST");
            }
            if (winner.TotalInterestRate == lowestRate)
                reasonCodes.Add("LOWEST_INTEREST_RATE");
            if (eligibleOffers.Any(offer => offer.LoanPeriodYears < winner.LoanPeriodYears))
            {
                reasonCodes.Add("LONGER_REPAYMENT_PERIOD");
            }

            application.Recommendation = new MortgageRecommendation
            {
                OfferId = winner.Id,
                BankName = winner.BankName,
                Score = ranked.Score,
                ReasonCodes = reasonCodes
            };

            return new RecommendationResult(
                ApplicationStore.Snapshot(application.Recommendation),
                null,
                null);
        });
    }

    private static decimal CalculateScore(
        MortgageOffer offer,
        decimal lowestRate,
        decimal lowestPayment,
        decimal lowestRepayment)
    {
        var rateScore = RelativeScore(lowestRate, offer.TotalInterestRate);
        var paymentScore = RelativeScore(lowestPayment, offer.MonthlyPayment);
        var repaymentScore = RelativeScore(lowestRepayment, offer.TotalRepayment);

        return decimal.Round(
            (rateScore * InterestRateWeight
             + paymentScore * MonthlyPaymentWeight
             + repaymentScore * TotalRepaymentWeight) * 100m,
            2,
            MidpointRounding.AwayFromZero);
    }

    private static decimal RelativeScore(decimal bestValue, decimal offerValue)
    {
        if (offerValue == 0m)
            return bestValue == 0m ? 1m : 0m;

        return bestValue / offerValue;
    }
}
