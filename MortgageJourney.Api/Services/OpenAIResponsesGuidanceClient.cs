using OpenAI.Responses;
using System.ClientModel;

namespace MortgageJourney.Api.Services;

#pragma warning disable OPENAI001
public sealed class OpenAIResponsesGuidanceClient : IMortgageGuidanceModelClient
{
    private readonly OpenAIResponseClient? _client;
    private readonly string _model;
    private readonly ILogger<OpenAIResponsesGuidanceClient> _logger;

    public OpenAIResponsesGuidanceClient(
        Microsoft.Extensions.Options.IOptions<MortgageGuidanceOptions> options,
        ILogger<OpenAIResponsesGuidanceClient> logger)
    {
        var settings = options.Value;
        _model = settings.Model;
        _logger = logger;

        if (!string.IsNullOrWhiteSpace(settings.ApiKey))
            _client = new OpenAIResponseClient(_model, settings.ApiKey);
    }

    public async Task<MortgageGuidanceModelResponse> CreateResponseAsync(
        string instructions,
        IReadOnlyList<MortgageGuidanceInputItem> input,
        IReadOnlyList<MortgageGuidanceToolDefinition> tools,
        CancellationToken cancellationToken)
    {
        if (_client is null)
        {
            throw new MortgageGuidanceProviderException(
                "COPILOT_PROVIDER_NOT_CONFIGURED",
                "Mortgage guidance is not configured.",
                StatusCodes.Status503ServiceUnavailable);
        }

        var inputItems = input.Select(ToResponseItem).ToArray();
        var options = new ResponseCreationOptions()
        {
            Instructions = instructions,
            StoredOutputEnabled = false,
            ParallelToolCallsEnabled = false,
            MaxOutputTokenCount = 2000
        };

        foreach (var tool in tools)
        {
            options.Tools.Add(ResponseTool.CreateFunctionTool(
                functionName: tool.Name,
                functionParameters: BinaryData.FromString(tool.JsonSchema),
                strictModeEnabled: true,
                functionDescription: tool.Description));
        }

        try
        {
            var result = await _client.CreateResponseAsync(
    inputItems,
    options,
    cancellationToken);
            var response = result.Value;
            var outputItems = response.OutputItems.ToArray();
            var calls = outputItems
    .OfType<FunctionCallResponseItem>()
    .Select(call => new MortgageGuidanceToolCall(
        call.CallId,
        call.FunctionName,
        call.FunctionArguments.ToString()))
    .ToArray();
            var status = response.Status?.ToString();
            var incompleteReason = response.IncompleteStatusDetails?.Reason?.ToString();

            _logger.LogInformation(
    "OpenAI Responses returned status {ResponseStatus}, {OutputItemCount} output items ({OutputItemTypes}), {FunctionCallCount} function calls, incomplete reason {IncompleteReason}.",
    status ?? "unknown",
    outputItems.Length,
    string.Join(",", outputItems.Select(item => item.GetType().Name)),
    calls.Length,
    incompleteReason ?? "none");

            return new MortgageGuidanceModelResponse(
    response.GetOutputText(),
    calls,
    status,
    incompleteReason);
        }
        catch (ClientResultException exception)
        {
            _logger.LogWarning(
    "OpenAI Responses request failed with upstream HTTP status {UpstreamStatusCode}.",
    exception.Status);

            if (exception.Status == StatusCodes.Status429TooManyRequests)
            {
                throw new MortgageGuidanceProviderException(
                    "COPILOT_PROVIDER_RATE_LIMITED",
                    "Mortgage guidance is temporarily rate limited.",
                    StatusCodes.Status503ServiceUnavailable);
            }

            throw new MortgageGuidanceProviderException(
                "COPILOT_PROVIDER_UNAVAILABLE",
                "Mortgage guidance is temporarily unavailable.",
                StatusCodes.Status503ServiceUnavailable);
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning(
                "OpenAI Responses network request failed with exception type {ExceptionType} and HTTP status {HttpStatusCode}.",
                exception.GetType().Name,
                exception.StatusCode?.ToString() ?? "unavailable");

            throw new MortgageGuidanceProviderException(
                "COPILOT_PROVIDER_UNAVAILABLE",
                "Mortgage guidance is temporarily unavailable.",
                StatusCodes.Status503ServiceUnavailable);
        }
    }

    private static ResponseItem ToResponseItem(MortgageGuidanceInputItem item) =>
        item.Kind switch
        {
            "user" => ResponseItem.CreateUserMessageItem(item.Content),
            "function_call" => new FunctionCallResponseItem(
                item.CallId!,
                item.Name!,
                BinaryData.FromString(item.Content)),
            "function_output" => new FunctionCallOutputResponseItem(
                item.CallId!,
                item.Content),
            _ => throw new InvalidOperationException("Unsupported guidance input item.")
        };
}
#pragma warning restore OPENAI001
