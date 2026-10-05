namespace MortgageJourney.Api.Dtos;

/// <summary>Optional financial overrides used to simulate a mortgage scenario.</summary>
public sealed record ScenarioSimulationRequest
{
    public decimal? PropertyPrice { get; init; }

    public decimal? DownPayment { get; init; }

    public int? LoanPeriodYears { get; init; }
}
