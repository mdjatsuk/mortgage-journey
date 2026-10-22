using System.ComponentModel.DataAnnotations;

namespace MortgageJourney.Api.Auth;

public sealed record MockSmartIdStartRequest
{
    [Required]
    [StringLength(32, MinimumLength = 1)]
    public required string UserId { get; init; }
}

public sealed record MockSmartIdConfirmRequest
{
    [Required]
    public Guid ChallengeId { get; init; }
}

public sealed record MockSmartIdChallengeResponse(
    Guid ChallengeId,
    string UserId,
    string DisplayName,
    DateTimeOffset ExpiresAt,
    string AuthenticationType,
    string Notice);

public sealed record MockSmartIdTokenResponse(
    string AccessToken,
    string TokenType,
    DateTimeOffset ExpiresAt,
    string AuthenticationType,
    string Notice);

public sealed record AuthenticatedUserResponse(
    string UserId,
    string DisplayName,
    string AuthenticationType);
