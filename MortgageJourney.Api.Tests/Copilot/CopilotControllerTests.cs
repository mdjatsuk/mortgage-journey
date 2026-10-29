using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MortgageJourney.Api.Controllers;
using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class CopilotControllerTests
{
    [Theory]
    [InlineData(StatusCodes.Status502BadGateway)]
    [InlineData(StatusCodes.Status503ServiceUnavailable)]
    [InlineData(StatusCodes.Status504GatewayTimeout)]
    public async Task Interact_PreservesStructuredProviderFailureStatus(int statusCode)
    {
        var controller = new CopilotController(new FailedOrchestrator(statusCode))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };

        var result = await controller.Interact(
            new CopilotInteractionRequest
            {
                Capability = "mortgage.guidance",
                Message = "Explain my affordability."
            },
            CancellationToken.None);

        var response = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(statusCode, response.StatusCode);
        var body = Assert.IsType<ApiErrorResponse>(response.Value);
        Assert.Equal("COPILOT_PROVIDER_FAILURE", body.Code);
        Assert.Empty(body.Issues);
    }

    private sealed class FailedOrchestrator(int statusCode) : IMortgageCopilotOrchestrator
    {
        public Task<CopilotOrchestrationResult> HandleAsync(
            CopilotInteractionRequest request,
            CopilotCallerContext caller,
            CancellationToken cancellationToken) =>
            Task.FromResult(new CopilotOrchestrationResult(
                null,
                "COPILOT_PROVIDER_FAILURE",
                "Mortgage guidance is temporarily unavailable.",
                statusCode));
    }
}
