namespace MortgageJourney.Api.Models;

public sealed class CopilotResponse
{
    public required string Message { get; init; }

    public UiAction UiAction { get; init; }

    public IReadOnlyList<string> MissingFields { get; init; } = [];

    public required ApplicationProgress Progress { get; init; }
}
