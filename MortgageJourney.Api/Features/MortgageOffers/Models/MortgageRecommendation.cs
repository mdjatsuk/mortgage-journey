namespace MortgageJourney.Api.Models;

public sealed class MortgageRecommendation
{
    public Guid OfferId { get; init; }

    public required string BankName { get; init; }

    public decimal Score { get; init; }

    public IReadOnlyList<string> ReasonCodes { get; init; } = [];
}
