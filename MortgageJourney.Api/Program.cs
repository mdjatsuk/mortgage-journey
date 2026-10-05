using Scalar.AspNetCore;
using MortgageJourney.Api.Services;
using System.Text.Json.Serialization;
using MortgageJourney.Api.BankAdapters;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
    .AddJsonOptions(options =>
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOpenApi();
builder.Services.AddSingleton<ApplicationStore>();
builder.Services.AddSingleton<IValidationService, ValidationService>();
builder.Services.AddSingleton<IApplicationService, ApplicationService>();
builder.Services.AddSingleton<IMortgageCalculationService, MortgageCalculationService>();
builder.Services.AddSingleton<IBankAdapter, BankAAdapter>();
builder.Services.AddSingleton<IBankAdapter, BankBAdapter>();
builder.Services.AddSingleton<IBankAdapter, BankCAdapter>();
builder.Services.AddSingleton<IOfferService, OfferService>();
builder.Services.AddSingleton<IRecommendationService, RecommendationService>();
builder.Services.AddSingleton<IApplicationSummaryService, ApplicationSummaryService>();
builder.Services.AddSingleton<IScenarioSimulationService, ScenarioSimulationService>();
builder.Services.AddSingleton<IApplicationProgressService, ApplicationProgressService>();
builder.Services.AddSingleton<IApplicationToolService, ApplicationToolService>();
builder.Services.AddSingleton<ICopilotService, PlaceholderCopilotService>();
builder.Services.AddSingleton<IKnowledgeService, StaticKnowledgeService>();

var mockOfferSettings = new MockOfferSettings();
builder.Configuration.GetSection("MockOffers").Bind(mockOfferSettings);
builder.Services.AddSingleton(mockOfferSettings);

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddSingleton<ISampleApplicationService, SampleApplicationService>();
}

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

if (app.Environment.IsDevelopment())
{
    app.MapPost(
            "/api/dev/sample-application",
            (ISampleApplicationService sampleApplicationService) =>
            {
                var application = sampleApplicationService.CreateSampleApplication();
                return Results.Created($"/api/applications/{application.Id}", application);
            })
        .WithName("CreateDevelopmentSampleApplication")
        .WithSummary("Create a pre-populated sample mortgage application for development testing.")
        .Produces<MortgageJourney.Api.Models.MortgageApplication>(StatusCodes.Status201Created);
}

app.Run();