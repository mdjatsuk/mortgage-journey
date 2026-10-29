using System.Net;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class MortgageGuidanceApplicationApiTests
{
    [Fact]
    public async Task Interact_RequiresAuthenticationAndHidesForeignApplicationsBeforeModelCall()
    {
        using var factory = new GuidanceApplicationApiFactory();
        using var anonymous = factory.CreateClient();
        using var unauthorized = await anonymous.PostAsJsonAsync(
            "/api/copilot/interactions",
            new
            {
                capability = "mortgage.guidance",
                message = "Explain my application.",
                applicationId = Guid.NewGuid()
            });
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        Assert.Equal(0, factory.Model.CallCount);

        using var owner = await TestAuthentication.CreateClientAsUserAsync(factory, "test-user-a");
        using var create = await owner.PostAsync("/api/applications", content: null);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        using var created = await JsonDocument.ParseAsync(await create.Content.ReadAsStreamAsync());
        var applicationId = created.RootElement.GetProperty("id").GetGuid();

        using var otherUser = await TestAuthentication.CreateClientAsUserAsync(factory, "test-user-b");
        using var foreign = await otherUser.PostAsJsonAsync(
            "/api/copilot/interactions",
            new
            {
                capability = "mortgage.guidance",
                message = "Explain my application.",
                applicationId
            });

        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var error = await JsonDocument.ParseAsync(await foreign.Content.ReadAsStreamAsync());
        Assert.Equal("APPLICATION_NOT_FOUND", error.RootElement.GetProperty("code").GetString());
        Assert.Equal(0, factory.Model.CallCount);
    }

    [Fact]
    public async Task Interact_OwnerGetsReadOnlyApplicationReviewToolsBoundToRequestContext()
    {
        using var factory = new GuidanceApplicationApiFactory();
        using var client = await TestAuthentication.CreateClientAsUserAsync(factory, "test-user-a");
        using var create = await client.PostAsync("/api/applications", content: null);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        using var created = await JsonDocument.ParseAsync(await create.Content.ReadAsStreamAsync());
        var applicationId = created.RootElement.GetProperty("id").GetGuid();

        factory.Model.Reset("get_application_review");
        using var response = await client.PostAsJsonAsync(
            "/api/copilot/interactions",
            new
            {
                capability = "mortgage.guidance",
                message = "Is my application ready to submit?",
                language = "en",
                applicationId
            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        Assert.Equal("mortgage.guidance", json.RootElement.GetProperty("capability").GetString());
        Assert.Equal(2, factory.Model.CallCount);

        Assert.Contains("get_application_overview", factory.Model.LastTools);
        Assert.Contains("get_application_offers", factory.Model.LastTools);
        Assert.Contains("get_application_review", factory.Model.LastTools);
        Assert.Contains("get_application_document_analyses", factory.Model.LastTools);
        Assert.DoesNotContain("get_mortgage_scenario", factory.Model.LastTools);
        Assert.DoesNotContain("get_scenario_offers", factory.Model.LastTools);
        Assert.Contains("canSubmit", factory.Model.FunctionOutput);
        Assert.Contains("blockingIssues", factory.Model.FunctionOutput);
        using var toolOutput = JsonDocument.Parse(factory.Model.FunctionOutput);
        Assert.False(toolOutput.RootElement.TryGetProperty("personalInfo", out _));

        using var unchanged = await client.GetAsync($"/api/applications/{applicationId}");
        using var application = await JsonDocument.ParseAsync(
            await unchanged.Content.ReadAsStreamAsync());
        Assert.Equal("Draft", application.RootElement.GetProperty("status").GetString());
        Assert.Empty(application.RootElement.GetProperty("offers").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, application.RootElement.GetProperty("submittedAt").ValueKind);
    }

    [Fact]
    public async Task Interact_RejectsModelSuppliedApplicationOrDocumentIdentifiers()
    {
        using var factory = new GuidanceApplicationApiFactory();
        using var client = await TestAuthentication.CreateClientAsUserAsync(factory, "test-user-a");
        using var create = await client.PostAsync("/api/applications", content: null);
        using var created = await JsonDocument.ParseAsync(await create.Content.ReadAsStreamAsync());
        var applicationId = created.RootElement.GetProperty("id").GetGuid();

        factory.Model.Reset(
            "get_application_document_analyses",
            $$"""{"applicationId":"{{Guid.NewGuid()}}","documentId":"{{Guid.NewGuid()}}"}""");
        using var response = await client.PostAsJsonAsync(
            "/api/copilot/interactions",
            new
            {
                capability = "mortgage.guidance",
                message = "Read my document analysis.",
                applicationId
            });

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        using var error = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        Assert.Equal("COPILOT_INVALID_TOOL_CALL", error.RootElement.GetProperty("code").GetString());
        Assert.Empty(factory.Model.FunctionOutput);
    }

    [Fact]
    public async Task Interact_ReportsSavedDocumentAnalysisAsStaleWithoutExposingDocumentText()
    {
        using var factory = new GuidanceApplicationApiFactory();
        using var client = await TestAuthentication.CreateClientAsUserAsync(factory, "test-user-a");
        using var create = await client.PostAsync("/api/applications", content: null);
        using var created = await JsonDocument.ParseAsync(await create.Content.ReadAsStreamAsync());
        var applicationId = created.RootElement.GetProperty("id").GetGuid();

        using var employment = await client.PutAsJsonAsync(
            $"/api/applications/{applicationId}/employment",
            new
            {
                employmentType = "Employed",
                monthlyNetIncome = 3500m,
                otherMonthlyIncome = 0m
            });
        Assert.Equal(HttpStatusCode.OK, employment.StatusCode);

        using var upload = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(
            "Jane Doe Fictional Employer May 2026 Net income 3500 EUR monthly"));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        upload.Add(file, "file", "synthetic.txt");
        using var uploaded = await client.PostAsync(
            $"/api/applications/{applicationId}/documents",
            upload);
        Assert.Equal(HttpStatusCode.Created, uploaded.StatusCode);
        using var uploadJson = await JsonDocument.ParseAsync(await uploaded.Content.ReadAsStreamAsync());
        var documentId = uploadJson.RootElement.GetProperty("documentId").GetGuid();

        using var analysis = await client.PostAsync(
            $"/api/applications/{applicationId}/documents/{documentId}/analyze",
            content: null);
        Assert.Equal(HttpStatusCode.OK, analysis.StatusCode);

        using var changedEmployment = await client.PutAsJsonAsync(
            $"/api/applications/{applicationId}/employment",
            new
            {
                employmentType = "Employed",
                monthlyNetIncome = 4000m,
                otherMonthlyIncome = 0m
            });
        Assert.Equal(HttpStatusCode.OK, changedEmployment.StatusCode);

        factory.Model.Reset("get_application_document_analyses");
        using var interaction = await client.PostAsJsonAsync(
            "/api/copilot/interactions",
            new
            {
                capability = "mortgage.guidance",
                message = "Explain my saved document analysis.",
                applicationId
            });
        Assert.Equal(HttpStatusCode.OK, interaction.StatusCode);
        using var toolOutput = JsonDocument.Parse(factory.Model.FunctionOutput);
        var documentResult = toolOutput.RootElement.GetProperty("documents").EnumerateArray().Single();
        Assert.True(documentResult.GetProperty("analysisIsStale").GetBoolean());
        Assert.NotEmpty(documentResult.GetProperty("warnings").EnumerateArray());
        Assert.False(documentResult.TryGetProperty("sourceEvidence", out _));
        Assert.False(documentResult.TryGetProperty("documentText", out _));
    }
}

public sealed class GuidanceApplicationApiFactory : WebApplicationFactory<Program>
{
    public RecordingMortgageGuidanceModelClient Model { get; } = new();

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
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IMortgageGuidanceModelClient>();
            services.AddSingleton<IMortgageGuidanceModelClient>(Model);
            services.RemoveAll<IDocumentIntelligenceModelClient>();
            services.AddSingleton<IDocumentIntelligenceModelClient>(
                new SyntheticDocumentModelClient());
        });
    }
}

public sealed class RecordingMortgageGuidanceModelClient : IMortgageGuidanceModelClient
{
    private int _callCount;
    private string _toolName = "get_application_review";
    private string _arguments = "{}";

    public int CallCount => _callCount;

    public IReadOnlyList<string> LastTools { get; private set; } = [];

    public string FunctionOutput { get; private set; } = string.Empty;

    public void Reset(string toolName, string arguments = "{}")
    {
        _callCount = 0;
        _toolName = toolName;
        _arguments = arguments;
        LastTools = [];
        FunctionOutput = string.Empty;
    }

    public Task<MortgageGuidanceModelResponse> CreateResponseAsync(
        string instructions,
        IReadOnlyList<MortgageGuidanceInputItem> input,
        IReadOnlyList<MortgageGuidanceToolDefinition> tools,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _callCount++;
        LastTools = tools.Select(tool => tool.Name).ToArray();
        if (_callCount == 1)
        {
            return Task.FromResult(new MortgageGuidanceModelResponse(
                null,
                [new MortgageGuidanceToolCall("test-call", _toolName, _arguments)]));
        }

        FunctionOutput = input
            .LastOrDefault(item => item.Kind == "function_output")
            ?.Content ?? string.Empty;
        return Task.FromResult(new MortgageGuidanceModelResponse(
            "The backend review is available.",
            []));
    }
}
