using System.ComponentModel.DataAnnotations;

namespace MortgageJourney.Api.Dtos;

public sealed record CopilotInteractionRequest
{
    [Required]
    [StringLength(80, MinimumLength = 1)]
    public required string Capability { get; init; }

    [Required]
    [StringLength(1000, MinimumLength = 1)]
    public required string Message { get; init; }

    [StringLength(40, MinimumLength = 2)]
    public string? Language { get; init; }

    public Guid? ScenarioId { get; init; }

    public Guid? ApplicationId { get; init; }
}
