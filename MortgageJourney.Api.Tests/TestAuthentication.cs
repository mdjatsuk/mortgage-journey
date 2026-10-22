using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace MortgageJourney.Api.Tests;

internal static class TestAuthentication
{
    public const string TestSigningKey =
        "test-only-signing-key-which-is-at-least-32-bytes-long";

    public static async Task<HttpClient> CreateClientAsUserAsync(
        WebApplicationFactory<Program> factory,
        string userId)
    {
        var client = factory.CreateClient();
        using var start = await client.PostAsJsonAsync(
            "/api/auth/mock-smart-id/start",
            new { userId });
        start.EnsureSuccessStatusCode();
        using var challenge = await JsonDocument.ParseAsync(
            await start.Content.ReadAsStreamAsync());
        var challengeId = challenge.RootElement.GetProperty("challengeId").GetGuid();

        using var confirm = await client.PostAsJsonAsync(
            "/api/auth/mock-smart-id/confirm",
            new { challengeId });
        confirm.EnsureSuccessStatusCode();
        using var token = await JsonDocument.ParseAsync(
            await confirm.Content.ReadAsStreamAsync());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            token.RootElement.GetProperty("accessToken").GetString());
        return client;
    }
}

public sealed class DevelopmentApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:Jwt:Issuer"] = "mortgage-journey-tests",
                ["Authentication:Jwt:Audience"] = "mortgage-journey-api-tests",
                ["Authentication:Jwt:SigningKey"] = TestAuthentication.TestSigningKey,
                ["Authentication:Jwt:AccessTokenLifetimeMinutes"] = "15",
                ["Authentication:Jwt:LoginChallengeLifetimeMinutes"] = "3"
            }));
    }
}
