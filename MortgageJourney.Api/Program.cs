using Scalar.AspNetCore;
using MortgageJourney.Api.Services;
using MortgageJourney.Api.Dtos;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json.Serialization;
using MortgageJourney.Api.BankAdapters;
using System.Threading.RateLimiting;
using System.Text;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using MortgageJourney.Api.Auth;
using Microsoft.OpenApi.Models;
using Microsoft.AspNetCore.Http.Features;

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
builder.Services.Configure<FormOptions>(options =>
    options.MultipartBodyLengthLimit = 6 * 1024 * 1024);
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "Paste the access token from simulated authentication."
        };
        return Task.CompletedTask;
    });
    options.AddOperationTransformer((operation, context, _) =>
    {
        var metadata = context.Description.ActionDescriptor.EndpointMetadata;
        if (metadata.OfType<IAuthorizeData>().Any() &&
            !metadata.OfType<IAllowAnonymous>().Any())
        {
            operation.Security.Add(new OpenApiSecurityRequirement
            {
                [new OpenApiSecurityScheme
                {
                    Reference = new OpenApiReference
                    {
                        Type = ReferenceType.SecurityScheme,
                        Id = "Bearer"
                    }
                }] = Array.Empty<string>()
            });
        }

        return Task.CompletedTask;
    });
});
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
    options.AddPolicy("mock-auth", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 60,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    options.OnRejected = (context, _) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        var isMockAuthentication = context.HttpContext.GetEndpoint()?
            .Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName == "mock-auth";
        return new ValueTask(context.HttpContext.Response.WriteAsJsonAsync(
            new ApiErrorResponse(
                isMockAuthentication ? "AUTH_RATE_LIMITED" : "COPILOT_RATE_LIMITED",
                isMockAuthentication
                    ? "Too many mock authentication requests. Please try again later."
                    : "Too many Copilot requests. Please try again later.",
                [])));
    };
});
builder.Services.AddHttpContextAccessor();
builder.Services
    .AddOptions<JwtOptions>()
    .Bind(builder.Configuration.GetSection(JwtOptions.SectionName))
    .Validate(options =>
            !string.IsNullOrWhiteSpace(options.Issuer) &&
            !string.IsNullOrWhiteSpace(options.Audience) &&
            !string.IsNullOrWhiteSpace(options.SigningKey) &&
            Encoding.UTF8.GetByteCount(options.SigningKey) >= 32 &&
            options.AccessTokenLifetimeMinutes is >= 1 and <= 60 &&
            options.LoginChallengeLifetimeMinutes is >= 1 and <= 10,
        "JWT issuer, audience, a signing key of at least 32 bytes, and valid token/challenge lifetimes are required.")
    .ValidateOnStart();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IMockSmartIdAuthService, MockSmartIdAuthService>();
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        var jwt = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
            ?? new JwtOptions();
        options.MapInboundClaims = false;
        options.SaveToken = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(jwt.SigningKey ?? string.Empty)),
            RequireExpirationTime = true,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
            NameClaimType = JwtRegisteredClaimNames.Sub
        };
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = context =>
            {
                if (string.IsNullOrWhiteSpace(
                        context.Principal?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value))
                {
                    context.Fail("The access token has no subject.");
                }

                return Task.CompletedTask;
            }
        };
    });
builder.Services.AddAuthorization();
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
builder.Services.AddSingleton<IApplicationReviewService, ApplicationReviewService>();
builder.Services.AddSingleton<IScenarioSimulationService, ScenarioSimulationService>();
builder.Services.AddSingleton<IApplicationProgressService, ApplicationProgressService>();
builder.Services.AddSingleton<IApplicationSubmissionService, ApplicationSubmissionService>();
builder.Services.AddSingleton<IApplicationToolService, ApplicationToolService>();
builder.Services.AddSingleton<ApplicationDocumentStore>();
builder.Services.AddSingleton<DocumentTextExtractor>();
builder.Services.AddSingleton<IDocumentIntelligenceModelClient, OpenAIDocumentIntelligenceModelClient>();
builder.Services.AddSingleton<DocumentIntelligenceService>();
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
    app.MapScalarApiReference(options =>
        options.AddHttpAuthentication("Bearer", _ => { }));
}

app.UseHttpsRedirection();

if (app.Environment.IsDevelopment())
{
    app.UseCors("DevelopmentFrontend");
}

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

if (app.Environment.IsDevelopment())
{
    app.MapPost(
            "/api/dev/sample-application",
            (
                ISampleApplicationService sampleApplicationService,
                IApplicationProgressService progressService,
                HttpContext httpContext) =>
            {
                var ownerUserId = httpContext.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (string.IsNullOrWhiteSpace(ownerUserId))
                    return Results.Unauthorized();

                var application = sampleApplicationService.CreateSampleApplication(ownerUserId);
                var response = ApplicationResponse.From(
                    application,
                    progressService.GetCurrentStep(application));
                return Results.Created($"/api/applications/{application.Id}", response);
            })
        .RequireAuthorization()
        .WithName("CreateDevelopmentSampleApplication")
        .WithSummary("Create a pre-populated sample mortgage application for development testing.")
        .Produces<ApplicationResponse>(StatusCodes.Status201Created);
}

app.Run();

public partial class Program { }