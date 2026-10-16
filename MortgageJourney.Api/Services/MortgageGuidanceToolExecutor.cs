using System.Text.Json;
using System.Text.Json.Serialization;
using MortgageJourney.Api.Dtos;

namespace MortgageJourney.Api.Services;

public sealed class MortgageGuidanceToolExecutor(
    IMortgageScenarioService scenarioService,
    IKnowledgeService knowledgeService) : IMortgageGuidanceToolExecutor
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public Task<string> ExecuteAsync(
        string toolName,
        string arguments,
        Guid? scenarioId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var document = ParseArguments(arguments);
        var root = document.RootElement;

        var output = toolName switch
        {
            "get_mortgage_scenario" => GetScenario(root, scenarioId),
            "get_scenario_offers" => GetOffers(root, scenarioId),
            "get_affordability_assessments" => GetAssessments(root, scenarioId),
            "search_mortgage_knowledge" => SearchKnowledge(root),
            _ => throw new InvalidMortgageGuidanceToolCallException()
        };

        return Task.FromResult(JsonSerializer.Serialize(output, JsonOptions));
    }

    private object GetScenario(JsonElement arguments, Guid? scenarioId)
    {
        EnsureNoProperties(arguments);
        var details = GetScenarioDetails(scenarioId);
        var scenario = details.Scenario;
        return new
        {
            scenario.Id,
            scenario.PropertyPrice,
            scenario.DownPayment,
            scenario.LoanPeriodYears,
            scenario.MonthlyNetIncome,
            scenario.ExistingLoanPayments,
            scenario.OtherMonthlyIncome
        };
    }

    private object GetOffers(JsonElement arguments, Guid? scenarioId)
    {
        EnsureNoProperties(arguments);
        var details = GetScenarioDetails(scenarioId);
        return details.AssessedOffers
            .Select(item => MortgageOfferResponse.From(item.Offer))
            .ToArray();
    }

    private object GetAssessments(JsonElement arguments, Guid? scenarioId)
    {
        EnsureNoProperties(arguments);
        var details = GetScenarioDetails(scenarioId);
        return details.AssessedOffers
            .Select(item => new
            {
                item.Offer.Id,
                item.Offer.BankName,
                item.Assessment
            })
            .ToArray();
    }

    private object SearchKnowledge(JsonElement arguments)
    {
        EnsureOnlyProperties(arguments, "query");
        if (!arguments.TryGetProperty("query", out var query) ||
            query.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(query.GetString()) ||
            query.GetString()!.Length > 100)
        {
            throw new InvalidMortgageGuidanceToolCallException();
        }

        return knowledgeService.GetTopic(query.GetString()!) is { } article
            ? article
            : new { error = "No matching knowledge article was found." };
    }

    private MortgageScenarioDetails GetScenarioDetails(Guid? scenarioId)
    {
        if (scenarioId is not Guid id)
            throw new InvalidMortgageGuidanceToolCallException();

        return scenarioService.GetScenarioDetails(id)
            ?? throw new MortgageGuidanceScenarioNotFoundException();
    }

    private static JsonDocument ParseArguments(string arguments)
    {
        try
        {
            var document = JsonDocument.Parse(arguments);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                document.Dispose();
                throw new InvalidMortgageGuidanceToolCallException();
            }

            return document;
        }
        catch (JsonException)
        {
            throw new InvalidMortgageGuidanceToolCallException();
        }
    }

    private static void EnsureNoProperties(JsonElement arguments) =>
        EnsureOnlyProperties(arguments);

    private static void EnsureOnlyProperties(JsonElement arguments, params string[] allowed)
    {
        if (arguments.EnumerateObject().Any(property =>
                !allowed.Contains(property.Name, StringComparer.Ordinal)))
        {
            throw new InvalidMortgageGuidanceToolCallException();
        }
    }
}

public interface IMortgageGuidanceToolExecutor
{
    Task<string> ExecuteAsync(
        string toolName,
        string arguments,
        Guid? scenarioId,
        CancellationToken cancellationToken);
}

public sealed class InvalidMortgageGuidanceToolCallException : Exception;

public sealed class MortgageGuidanceScenarioNotFoundException : Exception;
