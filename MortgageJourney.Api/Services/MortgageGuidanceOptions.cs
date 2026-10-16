namespace MortgageJourney.Api.Services;

public sealed class MortgageGuidanceOptions
{
    public const string SectionName = "MortgageGuidance";
    public const string DefaultModel = "gpt-5-mini";

    public string? ApiKey { get; set; }

    public string Model { get; set; } = DefaultModel;

    public int RequestTimeoutSeconds { get; set; } = 20;
}
