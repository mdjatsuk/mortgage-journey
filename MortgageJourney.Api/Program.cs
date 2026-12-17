using Scalar.AspNetCore;
using MortgageJourney.Api.Dtos;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using MortgageJourney.Api.Auth;
using MortgageJourney.Api.Services;
using MortgageJourney.Api.Infrastructure.DependencyInjection;
using Microsoft.OpenApi.Models;
using Microsoft.AspNetCore.Http.Features;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddUserSecrets<Program>(optional: true);

// Local demo authentication uses an ephemeral key unless explicitly configured.
// Production and Test retain their existing explicit configuration requirements.
if (builder.Environment.IsDevelopment())
{
    var jwt = builder.Configuration.GetSection(JwtOptions.SectionName);
    if (string.IsNullOrWhiteSpace(jwt["Issuer"]))
        jwt["Issuer"] = "mortgage-journey-local";
    if (string.IsNullOrWhiteSpace(jwt["Audience"]))
        jwt["Audience"] = "mortgage-journey-api";
    if (string.IsNullOrWhiteSpace(jwt["SigningKey"]))
        jwt["SigningKey"] = Convert.ToHexString(
            System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
}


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
builder.Services.AddMortgageAuthentication(builder.Configuration);
builder.Services.AddMortgageApplications();
builder.Services.AddMortgageScenarios();
builder.Services.AddMortgageOffers(builder.Configuration);
builder.Services.AddDocumentIntelligence();
builder.Services.AddMortgageCopilot(builder.Configuration);
builder.Services.AddDevelopmentSampleApplication(builder.Environment);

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