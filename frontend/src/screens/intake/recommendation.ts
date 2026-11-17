import { offerPassesChecks, type ApiOffer, type Recommendation } from '../../lib/api'

// Match the backend's weighted recommendation, rather than independently
// declaring the cheapest full-term repayment to be the universal winner.
export function recommendIndicativeOffers(offers: ApiOffer[]): Recommendation | null {
  const eligible = offers.filter(offerPassesChecks)
  if (!eligible.length) return null
  const minRate = Math.min(...eligible.map((offer) => offer.interestRate))
  const minMonthly = Math.min(...eligible.map((offer) => offer.monthlyPayment))
  const minTotal = Math.min(...eligible.map((offer) => offer.totalRepayment))
  const relative = (best: number, value: number) => value === 0 ? (best === 0 ? 1 : 0) : best / value
  const rank = eligible.map((offer) => ({
    offer,
    score: Math.round((relative(minRate, offer.interestRate) * 0.4 +
      relative(minMonthly, offer.monthlyPayment) * 0.3 +
      relative(minTotal, offer.totalRepayment) * 0.3) * 10000) / 100,
  })).sort((a, b) => b.score - a.score || a.offer.bankName.localeCompare(b.offer.bankName))
  const winner = rank[0]
  return {
    bankName: winner.offer.bankName,
    score: winner.score,
    reasonCodes: [
      ...(winner.offer.interestRate === minRate ? ['LOWEST_INTEREST_RATE'] : []),
      ...(winner.offer.monthlyPayment === minMonthly ? ['LOWEST_MONTHLY_PAYMENT'] : []),
      ...(winner.offer.totalRepayment === minTotal ? ['LOWEST_TOTAL_REPAYMENT'] : []),
    ],
  }
}

