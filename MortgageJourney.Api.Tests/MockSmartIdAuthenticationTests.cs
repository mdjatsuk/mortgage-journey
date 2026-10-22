using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using MortgageJourney.Api.Auth;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class MockSmartIdAuthenticationTests(DevelopmentApiFactory factory)
    : IClassFixture<DevelopmentApiFactory>
{
    [Fact]
    public async Task MockLogin_IssuesShortLivedBearerTokenForPredefinedUser()
    {
        using var client = factory.CreateClient();
        using var start = await client.PostAsJsonAsync(
            "/api/auth/mock-smart-id/start",
            new { userId = "test-user-a" });
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        using var challenge = await JsonDocument.ParseAsync(
            await start.Content.ReadAsStreamAsync());
        Assert.Equal(
            "simulated-smart-id",
            challenge.RootElement.GetProperty("authenticationType").GetString());
        Assert.Contains(
            "not real Smart-ID",
            challenge.RootElement.GetProperty("notice").GetString());

        using var confirm = await client.PostAsJsonAsync(
            "/api/auth/mock-smart-id/confirm",
            new
            {
                challengeId = challenge.RootElement.GetProperty("challengeId").GetGuid()
            });
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
        using var token = await JsonDocument.ParseAsync(
            await confirm.Content.ReadAsStreamAsync());
        var accessToken = token.RootElement.GetProperty("accessToken").GetString()!;
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", accessToken);

        using var me = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        using var identity = await JsonDocument.ParseAsync(await me.Content.ReadAsStreamAsync());
        Assert.Equal("test-user-a", identity.RootElement.GetProperty("userId").GetString());
        Assert.Equal(
            "simulated-smart-id",
            identity.RootElement.GetProperty("authenticationType").GetString());
    }

    [Fact]
    public async Task Confirm_RejectsInvalidExpiredAndReplayedChallenges()
    {
        using var client = factory.CreateClient();
        using var invalid = await client.PostAsJsonAsync(
            "/api/auth/mock-smart-id/confirm",
            new { challengeId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        using var start = await client.PostAsJsonAsync(
            "/api/auth/mock-smart-id/start",
            new { userId = "test-user-b" });
        using var challenge = await JsonDocument.ParseAsync(
            await start.Content.ReadAsStreamAsync());
        var challengeId = challenge.RootElement.GetProperty("challengeId").GetGuid();

        using var first = await client.PostAsJsonAsync(
            "/api/auth/mock-smart-id/confirm",
            new { challengeId });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        using var replay = await client.PostAsJsonAsync(
            "/api/auth/mock-smart-id/confirm",
            new { challengeId });
        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);
        using var error = await JsonDocument.ParseAsync(await replay.Content.ReadAsStreamAsync());
        Assert.Equal("AUTH_CHALLENGE_INVALID", error.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Start_RejectsUnknownMockUser()
    {
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            "/api/auth/mock-smart-id/start",
            new { userId = "unknown-user" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Me_RejectsInvalidAndExpiredTokens()
    {
        using var client = factory.CreateClient();
        foreach (var token in new[]
                 {
                     "not-a-jwt",
                     CreateToken(DateTime.UtcNow.AddMinutes(-2), DateTime.UtcNow.AddMinutes(-1)),
                     CreateToken(
                         DateTime.UtcNow.AddMinutes(-1),
                         DateTime.UtcNow.AddMinutes(5),
                         "wrong-test-signing-key-which-is-still-over-32-bytes")
                 })
        {
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", token);
            using var response = await client.GetAsync("/api/auth/me");
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [Fact]
    public async Task MockLoginEndpoints_AreUnavailableInProduction()
    {
        using var productionFactory = factory.WithWebHostBuilder(builder =>
            builder.UseEnvironment("Production"));
        using var client = productionFactory.CreateClient();

        using var start = await client.PostAsJsonAsync(
            "/api/auth/mock-smart-id/start",
            new { userId = "test-user-a" });
        using var confirm = await client.PostAsJsonAsync(
            "/api/auth/mock-smart-id/confirm",
            new { challengeId = Guid.NewGuid() });

        Assert.Equal(HttpStatusCode.NotFound, start.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, confirm.StatusCode);
    }

    [Fact]
    public void Confirm_RejectsExpiredChallengeAndConsumesIt()
    {
        var timeProvider = new AdjustableTimeProvider(DateTimeOffset.UtcNow);
        var service = new MockSmartIdAuthService(
            Options.Create(new JwtOptions
            {
                Issuer = "unit-test",
                Audience = "unit-test",
                SigningKey = TestAuthentication.TestSigningKey,
                LoginChallengeLifetimeMinutes = 1,
                AccessTokenLifetimeMinutes = 5
            }),
            timeProvider);
        var challenge = service.Start("test-user-a")!;

        timeProvider.Advance(TimeSpan.FromMinutes(1));

        Assert.Null(service.Confirm(challenge.ChallengeId));
        Assert.Null(service.Confirm(challenge.ChallengeId));
    }

    private static string CreateToken(
        DateTime notBefore,
        DateTime expires,
        string signingKey = TestAuthentication.TestSigningKey)
    {
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
            SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            "mortgage-journey-tests",
            "mortgage-journey-api-tests",
            [new Claim(JwtRegisteredClaimNames.Sub, "test-user-a")],
            notBefore,
            expires,
            credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private sealed class AdjustableTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan duration) => _now = _now.Add(duration);
    }
}
