using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace MortgageJourney.Api.Auth;

public sealed class MockSmartIdAuthService(
    IOptions<JwtOptions> options,
    TimeProvider timeProvider) : IMockSmartIdAuthService
{
    public const string SimulatedAuthenticationType = "simulated-smart-id";
    public const string SimulationNotice =
        "Simulated authentication for development only. This is not real Smart-ID verification.";

    private static readonly IReadOnlyDictionary<string, MockUser> Users =
        new Dictionary<string, MockUser>(StringComparer.Ordinal)
        {
            ["test-user-a"] = new("test-user-a", "Test User A"),
            ["test-user-b"] = new("test-user-b", "Test User B")
        };

    private readonly ConcurrentDictionary<Guid, LoginChallenge> _challenges = new();

    public MockSmartIdChallengeResponse? Start(string userId)
    {
        if (!Users.TryGetValue(userId, out var user))
            return null;

        var now = timeProvider.GetUtcNow();
        foreach (var item in _challenges)
        {
            if (item.Value.ExpiresAt <= now)
                _challenges.TryRemove(item.Key, out _);
        }

        var challengeId = Guid.NewGuid();
        var expiresAt = now.AddMinutes(options.Value.LoginChallengeLifetimeMinutes);
        _challenges[challengeId] = new LoginChallenge(user, expiresAt);

        return new MockSmartIdChallengeResponse(
            challengeId,
            user.Id,
            user.DisplayName,
            expiresAt,
            SimulatedAuthenticationType,
            SimulationNotice);
    }

    public MockSmartIdTokenResponse? Confirm(Guid challengeId)
    {
        if (!_challenges.TryRemove(challengeId, out var challenge) ||
            challenge.ExpiresAt <= timeProvider.GetUtcNow())
        {
            return null;
        }

        var settings = options.Value;
        var now = timeProvider.GetUtcNow();
        var expiresAt = now.AddMinutes(settings.AccessTokenLifetimeMinutes);
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, challenge.User.Id),
            new Claim(JwtRegisteredClaimNames.Name, challenge.User.DisplayName),
            new Claim("auth_method", SimulatedAuthenticationType),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SigningKey!)),
            SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            settings.Issuer,
            settings.Audience,
            claims,
            now.UtcDateTime,
            expiresAt.UtcDateTime,
            credentials);

        return new MockSmartIdTokenResponse(
            new JwtSecurityTokenHandler().WriteToken(token),
            "Bearer",
            expiresAt,
            SimulatedAuthenticationType,
            SimulationNotice);
    }

    private sealed record MockUser(string Id, string DisplayName);

    private sealed record LoginChallenge(MockUser User, DateTimeOffset ExpiresAt);
}
