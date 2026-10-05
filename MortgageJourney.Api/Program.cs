using Scalar.AspNetCore;
using MortgageJourney.Api.Services;
using System.Text.Json.Serialization;
using MortgageJourney.Api.BankAdapters;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
    .AddJsonOptions(options =>
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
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

var mockOfferSettings = new MockOfferSettings();
builder.Configuration.GetSection("MockOffers").Bind(mockOfferSettings);
builder.Services.AddSingleton(mockOfferSettings);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();