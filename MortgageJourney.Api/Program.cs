using Scalar.AspNetCore;
using MortgageJourney.Api.Services;
using MortgageJourney.Api.Dtos;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json.Serialization;
using MortgageJourney.Api.BankAdapters;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddUserSecrets<Program>(optional: true);

builder.Services.AddControllers()
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var issues = context.ModelState
                .SelectMany(entry => entry.Value?.Errors.Select(error =>
                    new ValidationIssue(
                        "INVALID_REQUEST",
                        entry.Key,
                        error.ErrorMessage)) ?? []);

            return new BadRequestObjectResult(new ApiErrorResponse(
                "INVALID_REQUEST",
                "The request data failed validation.",
                issues.ToArray()));
        };
    })
    .AddJsonOptions(options =>
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOpenApi();
builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy("copilot", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 20,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    options.OnRejected = (context, _) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        return new ValueTask(context.HttpContext.Response.WriteAsJsonAsync(
            new ApiErrorResponse(
                "COPILOT_RATE_LIMITED",
                "Too many Copilot requests. Please try again later.",
                [])));
    };
});
builder.Services.AddSingleton<ApplicationStore>();
builder.Services.AddSingleton<MortgageScenarioStore>();
builder.Services.AddSingleton<IValidationService, ValidationService>();
builder.Services.AddSingleton<IScenarioValidationService, ScenarioValidationService>();
builder.Services.AddSingleton<IApplicationService, ApplicationService>();
builder.Services.AddSingleton<IMortgageScenarioService, MortgageScenarioService>();
builder.Services.AddSingleton<IMortgageAffordabilityService, MortgageAffordabilityService>();
builder.Services.AddSingleton<IMortgageCalculationService, MortgageCalculationService>();
builder.Services.AddSingleton<IBankAdapter, BankAAdapter>();
builder.Services.AddSingleton<IBankAdapter, BankBAdapter>();
builder.Services.AddSingleton<IBankAdapter, BankCAdapter>();
builder.Services.AddSingleton<IOfferService, OfferService>();
builder.Services.AddSingleton<IRecommendationService, RecommendationService>();
builder.Services.AddSingleton<IApplicationSummaryService, ApplicationSummaryService>();
builder.Services.AddSingleton<IScenarioSimulationService, ScenarioSimulationService>();
builder.Services.AddSingleton<IApplicationProgressService, ApplicationProgressService>();
builder.Services.AddSingleton<IApplicationSubmissionService, ApplicationSubmissionService>();
builder.Services.AddSingleton<IApplicationToolService, ApplicationToolService>();
builder.Services.AddSingleton<ICopilotService, PlaceholderCopilotService>();
builder.Services.AddSingleton<IKnowledgeService, StaticKnowledgeService>();
builder.Services.Configure<MortgageGuidanceOptions>(options =>
{
    builder.Configuration.GetSection(MortgageGuidanceOptions.SectionName).Bind(options);
    options.ApiKey ??= builder.Configuration["OPENAI_API_KEY"];
    options.Model = builder.Configuration["MORTGAGE_GUIDANCE_MODEL"] ?? options.Model;
    Console.WriteLine(
    $"API Key loaded: {!string.IsNullOrWhiteSpace(options.ApiKey)}"
);
});

builder.Services.AddSingleton<IMortgageGuidanceModelClient, OpenAIResponsesGuidanceClient>();
builder.Services.AddSingleton<IMortgageGuidanceToolExecutor, MortgageGuidanceToolExecutor>();
builder.Services.AddSingleton<IMortgageGuidanceAgent, MortgageGuidanceAgent>();
builder.Services.AddSingleton<ICopilotCapability, KnowledgeLookupCopilotCapability>();
builder.Services.AddSingleton<ICopilotCapability, MortgageGuidanceCopilotCapability>();
builder.Services.AddSingleton<ICopilotCapability, ApplicationProgressCopilotCapability>();
builder.Services.AddSingleton<IMortgageCopilotOrchestrator, MortgageCopilotOrchestrator>();

var mockOfferSettings = new MockOfferSettings();
builder.Configuration.GetSection("MockOffers").Bind(mockOfferSettings);
builder.Services.AddSingleton(mockOfferSettings);

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddSingleton<ISampleApplicationService, SampleApplicationService>();
}

var frontendOrigins = builder.Configuration
    .GetSection("FrontendCors:AllowedOrigins")
    .Get<string[]>() ?? [];
builder.Services.AddCors(options =>
    options.AddPolicy("DevelopmentFrontend", policy =>
        policy.WithOrigins(frontendOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()));

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseHttpsRedirection();

if (app.Environment.IsDevelopment())
{
    app.UseCors("DevelopmentFrontend");
}

app.UseRateLimiter();
app.UseAuthorization();

app.MapControllers();

if (app.Environment.IsDevelopment())
{
    app.MapPost(
            "/api/dev/sample-application",
            (
                ISampleApplicationService sampleApplicationService,
                IApplicationProgressService progressService) =>
            {
                var application = sampleApplicationService.CreateSampleApplication();
                var response = ApplicationResponse.From(
                    application,
                    progressService.GetCurrentStep(application));
                return Results.Created($"/api/applications/{application.Id}", response);
            })
        .WithName("CreateDevelopmentSampleApplication")
        .WithSummary("Create a pre-populated sample mortgage application for development testing.")
        .Produces<ApplicationResponse>(StatusCodes.Status201Created);
}

app.Run();

public partial class Program { }