namespace MortgageJourney.Api.Services;

public sealed record MortgageGuidanceToolDefinition(
    string Name,
    string Description,
    string JsonSchema);

public sealed record MortgageGuidanceInputItem(
    string Kind,
    string Content,
    string? CallId = null,
    string? Name = null);

public sealed record MortgageGuidanceToolCall(
    string CallId,
    string Name,
    string Arguments);

public sealed record MortgageGuidanceModelResponse(
    string? Text,
    IReadOnlyList<MortgageGuidanceToolCall> ToolCalls,
    string? Status = null,
    string? IncompleteReason = null);

public interface IMortgageGuidanceModelClient
{
    Task<MortgageGuidanceModelResponse> CreateResponseAsync(
        string instructions,
        IReadOnlyList<MortgageGuidanceInputItem> input,
        IReadOnlyList<MortgageGuidanceToolDefinition> tools,
        CancellationToken cancellationToken);
}

public sealed record MortgageGuidanceResult(
    string? Message,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    int? HttpStatusCode = null);

public interface IMortgageGuidanceAgent
{
    Task<MortgageGuidanceResult> AnswerAsync(
        string question,
        string? language,
        Guid? scenarioId,
        CancellationToken cancellationToken,
        Guid? applicationId = null,
        string? userId = null);
}
