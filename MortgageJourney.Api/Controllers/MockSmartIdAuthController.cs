using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MortgageJourney.Api.Auth;
using MortgageJourney.Api.Dtos;

namespace MortgageJourney.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class MockSmartIdAuthController(
    IMockSmartIdAuthService authService,
    IHostEnvironment environment) : ControllerBase
{
    [HttpPost("mock-smart-id/start")]
    [AllowAnonymous]
    [EnableRateLimiting("mock-auth")]
    [ProducesResponseType<MockSmartIdChallengeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    public ActionResult<MockSmartIdChallengeResponse> Start(
        MockSmartIdStartRequest request)
    {
        if (!IsMockAuthenticationEnabled())
            return NotFound();

        var challenge = authService.Start(request.UserId);
        return challenge is null
            ? BadRequest(Error("MOCK_USER_UNAVAILABLE", "The requested mock user is unavailable."))
            : Ok(challenge);
    }

    [HttpPost("mock-smart-id/confirm")]
    [AllowAnonymous]
    [EnableRateLimiting("mock-auth")]
    [ProducesResponseType<MockSmartIdTokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    public ActionResult<MockSmartIdTokenResponse> Confirm(
        MockSmartIdConfirmRequest request)
    {
        if (!IsMockAuthenticationEnabled())
            return NotFound();

        var token = authService.Confirm(request.ChallengeId);
        return token is null
            ? BadRequest(Error(
                "AUTH_CHALLENGE_INVALID",
                "The mock login challenge is invalid, expired, or already used."))
            : Ok(token);
    }

    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType<AuthenticatedUserResponse>(StatusCodes.Status200OK)]
    public ActionResult<AuthenticatedUserResponse> Me()
    {
        var userId = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        if (string.IsNullOrWhiteSpace(userId))
            return Unauthorized();

        return Ok(new AuthenticatedUserResponse(
            userId,
            User.FindFirst(JwtRegisteredClaimNames.Name)?.Value ?? userId,
            User.FindFirst("auth_method")?.Value ?? "unknown"));
    }

    private bool IsMockAuthenticationEnabled() =>
        environment.IsDevelopment() || environment.IsEnvironment("Test");

    private static ApiErrorResponse Error(string code, string message) =>
        new(code, message, []);
}
