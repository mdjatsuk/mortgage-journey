using System.ComponentModel.DataAnnotations;

namespace MortgageJourney.Api.Dtos;

/// <summary>Request to create an owned application from a guest scenario.</summary>
public sealed record ConvertMortgageScenarioRequest
{
    /// <summary>Identifier of the guest scenario.</summary>
    [Required]
    public required Guid ScenarioId { get; init; }

    /// <summary>One-time secret returned only when the guest scenario is created.</summary>
    [Required]
    [StringLength(128, MinimumLength = 32)]
    public required string ConversionToken { get; init; }
}
