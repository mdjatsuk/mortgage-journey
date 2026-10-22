using MortgageJourney.Api.Dtos;

namespace MortgageJourney.Api.Services;

public sealed class MortgageCopilotOrchestrator(
    IEnumerable<ICopilotCapability> capabilities,
    IMortgageScenarioService scenarioService,
    IApplicationToolService applicationToolService) : IMortgageCopilotOrchestrator
{
    private static readonly IReadOnlyDictionary<string, IReadOnlySet<CopilotAudience>>
        AllowedCapabilities = new Dictionary<string, IReadOnlySet<CopilotAudience>>(
            StringComparer.OrdinalIgnoreCase)
        {
            ["knowledge.lookup"] = new HashSet<CopilotAudience>
            {
                CopilotAudience.Guest,
                CopilotAudience.AuthenticatedApplication
            },
            ["mortgage.guidance"] = new HashSet<CopilotAudience>
            {
                CopilotAudience.Guest,
                CopilotAudience.AuthenticatedApplication
            },
            ["application.progress"] = new HashSet<CopilotAudience>
            {
                CopilotAudience.AuthenticatedApplication
            }
        };

    private readonly IReadOnlyDictionary<string, ICopilotCapability> _capabilities =
        CreateCapabilityMap(capabilities);

    public async Task<CopilotOrchestrationResult> HandleAsync(
        CopilotInteractionRequest request,
        CopilotCallerContext caller,
        CancellationToken cancellationToken)
    {
        if (request.ScenarioId is not null && request.ApplicationId is not null)
        {
            return Failure(
                "COPILOT_CONTEXT_AMBIGUOUS",
                "Provide either a scenarioId or an applicationId, not both.",
                StatusCodes.Status400BadRequest);
        }

        if (request.ApplicationId is Guid requestedApplicationId)
        {
            if (caller.Audience != CopilotAudience.AuthenticatedApplication ||
                string.IsNullOrWhiteSpace(caller.UserId))
            {
                return Failure(
                    "APPLICATION_AUTHENTICATION_REQUIRED",
                    "Authentication is required for application-specific guidance.",
                    StatusCodes.Status401Unauthorized);
            }

            if (!applicationToolService.IsOwnedBy(requestedApplicationId, caller.UserId))
            {
                return Failure(
                    "APPLICATION_NOT_FOUND",
                    "Application was not found.",
                    StatusCodes.Status404NotFound);
            }
        }

        if (!AllowedCapabilities.TryGetValue(request.Capability, out var allowedAudiences) ||
            !_capabilities.TryGetValue(request.Capability, out var capability))
        {
            return Failure(
                "COPILOT_CAPABILITY_UNSUPPORTED",
                "The requested Copilot capability is not available.",
                StatusCodes.Status422UnprocessableEntity);
        }

        if (!allowedAudiences.Contains(caller.Audience))
        {
            return Failure(
                "COPILOT_CAPABILITY_FORBIDDEN",
                "The requested Copilot capability is not available for this interaction.",
                StatusCodes.Status403Forbidden);
        }

        if (capability.Name == "application.progress" &&
            (caller.ApplicationId is not Guid applicationId ||
             string.IsNullOrWhiteSpace(caller.UserId) ||
             !applicationToolService.IsOwnedBy(applicationId, caller.UserId)))
        {
            return Failure(
                "APPLICATION_CONTEXT_REQUIRED",
                "An authorized application context is required.",
                StatusCodes.Status403Forbidden);
        }

        if (request.ScenarioId is Guid scenarioId &&
            scenarioService.GetScenario(scenarioId) is null)
        {
            return Failure(
                "SCENARIO_NOT_FOUND",
                "Scenario was not found.",
                StatusCodes.Status404NotFound);
        }

        var context = new CopilotCapabilityContext(
            caller.Audience,
            request.ApplicationId is not null || capability.Name == "application.progress"
                ? caller.UserId
                : null,
            request.ApplicationId ?? (capability.Name == "application.progress"
                ? caller.ApplicationId
                : null),
            request.ScenarioId);
        var result = await capability.ExecuteAsync(request, context, cancellationToken);
        if (result is null)
        {
            return Failure(
                "COPILOT_CONTEXT_NOT_FOUND",
                "The requested Copilot context was not found.",
                StatusCodes.Status404NotFound);
        }

        if (result.ErrorCode is not null)
        {
            return Failure(
                result.ErrorCode,
                result.ErrorMessage ?? "Copilot interaction could not be completed.",
                result.HttpStatusCode ?? StatusCodes.Status503ServiceUnavailable);
        }

        return new CopilotOrchestrationResult(
            new CopilotInteractionResponse(
                Guid.NewGuid(),
                capability.Name,
                caller.Audience.ToString(),
                result.Message,
                result.Actions,
                result.MissingFields,
                result.Progress));
    }

    private static IReadOnlyDictionary<string, ICopilotCapability> CreateCapabilityMap(
        IEnumerable<ICopilotCapability> capabilities)
    {
        var capabilityMap = new Dictionary<string, ICopilotCapability>(
            StringComparer.OrdinalIgnoreCase);

        foreach (var capability in capabilities)
        {
            if (!capabilityMap.TryAdd(capability.Name, capability))
            {
                throw new InvalidOperationException(
                    $"Copilot capability '{capability.Name}' is registered more than once.");
            }
        }

        return capabilityMap;
    }

    private static CopilotOrchestrationResult Failure(
        string code,
        string message,
        int statusCode) =>
        new(null, code, message, statusCode);
}
