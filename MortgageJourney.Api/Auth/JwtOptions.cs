namespace MortgageJourney.Api.Auth;

public sealed class JwtOptions
{
    public const string SectionName = "Authentication:Jwt";

    public string? Issuer { get; set; }

    public string? Audience { get; set; }

    public string? SigningKey { get; set; }

    public int AccessTokenLifetimeMinutes { get; set; } = 15;

    public int LoginChallengeLifetimeMinutes { get; set; } = 3;
}
