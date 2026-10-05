namespace MortgageJourney.Api.Models;

public sealed record ApplicationProgress(
    int CompletionPercentage,
    string CurrentStep,
    ApplicationStatus Status);
