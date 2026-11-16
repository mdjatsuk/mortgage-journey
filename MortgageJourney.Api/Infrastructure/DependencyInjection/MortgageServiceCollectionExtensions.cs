using System.IdentityModel.Tokens.Jwt;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using MortgageJourney.Api.Auth;
using MortgageJourney.Api.BankAdapters;
using MortgageJourney.Api.Services;

namespace MortgageJourney.Api.Infrastructure.DependencyInjection;

public static class MortgageServiceCollectionExtensions
{
    public static IServiceCollection AddMortgageAuthentication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services
            .AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .Validate(options =>
                    !string.IsNullOrWhiteSpace(options.Issuer) &&
                    !string.IsNullOrWhiteSpace(options.Audience) &&
                    !string.IsNullOrWhiteSpace(options.SigningKey) &&
                    Encoding.UTF8.GetByteCount(options.SigningKey) >= 32 &&
                    options.AccessTokenLifetimeMinutes is >= 1 and <= 60 &&
                    options.LoginChallengeLifetimeMinutes is >= 1 and <= 10,
                "JWT issuer, audience, a signing key of at least 32 bytes, and valid token/challenge lifetimes are required.")
            .ValidateOnStart();

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IMockSmartIdAuthService, MockSmartIdAuthService>();
        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                var jwt = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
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
        services.AddAuthorization();
        return services;
    }

    public static IServiceCollection AddMortgageApplications(this IServiceCollection services)
    {
        services.AddSingleton<ApplicationStore>();
        services.AddSingleton<IValidationService, ValidationService>();
        services.AddSingleton<IApplicationService, ApplicationService>();
        services.AddSingleton<IApplicationSummaryService, ApplicationSummaryService>();
        services.AddSingleton<IApplicationReviewService, ApplicationReviewService>();
        services.AddSingleton<IScenarioSimulationService, ScenarioSimulationService>();
        services.AddSingleton<IApplicationProgressService, ApplicationProgressService>();
        services.AddSingleton<IApplicationSubmissionService, ApplicationSubmissionService>();
        services.AddSingleton<IApplicationToolService, ApplicationToolService>();
        return services;
    }

    public static IServiceCollection AddMortgageScenarios(this IServiceCollection services)
    {
        services.AddSingleton<MortgageScenarioStore>();
        services.AddSingleton<IScenarioValidationService, ScenarioValidationService>();
        services.AddSingleton<IMortgageScenarioService, MortgageScenarioService>();
        return services;
    }

    public static IServiceCollection AddMortgageOffers(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddSingleton<IMortgageAffordabilityService, MortgageAffordabilityService>();
        services.AddSingleton<GuestScenarioSimulationEngine>();
        services.AddSingleton<IMortgageCalculationService, MortgageCalculationService>();
        services.AddSingleton<IBankAdapter, BankAAdapter>();
        services.AddSingleton<IBankAdapter, BankBAdapter>();
        services.AddSingleton<IBankAdapter, BankCAdapter>();
        services.AddSingleton<IOfferService, OfferService>();
        services.AddSingleton<IRecommendationService, RecommendationService>();

        var mockOfferSettings = new MockOfferSettings();
        configuration.GetSection("MockOffers").Bind(mockOfferSettings);
        services.AddSingleton(mockOfferSettings);
        return services;
    }

    public static IServiceCollection AddDocumentIntelligence(this IServiceCollection services)
    {
        services.AddSingleton<ApplicationDocumentStore>();
        services.AddSingleton<DocumentTextExtractor>();
        services.AddSingleton<IDocumentIntelligenceModelClient, OpenAIDocumentIntelligenceModelClient>();
        services.AddSingleton<DocumentIntelligenceService>();
        return services;
    }

    public static IServiceCollection AddMortgageCopilot(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddSingleton<ICopilotService, PlaceholderCopilotService>();
        services.AddSingleton<IKnowledgeService, StaticKnowledgeService>();
        services.Configure<MortgageGuidanceOptions>(options =>
        {
            configuration.GetSection(MortgageGuidanceOptions.SectionName).Bind(options);
            options.ApiKey ??= configuration["OPENAI_API_KEY"];
            options.Model = configuration["MORTGAGE_GUIDANCE_MODEL"] ?? options.Model;
        });
        services.AddSingleton<IMortgageGuidanceModelClient, OpenAIResponsesGuidanceClient>();
        services.AddSingleton<IMortgageGuidanceToolExecutor, MortgageGuidanceToolExecutor>();
        services.AddSingleton<IMortgageGuidanceAgent, MortgageGuidanceAgent>();
        services.AddSingleton<MortgageJourney.Api.Controllers.MortgageConversationMemory>();
        services.AddSingleton<ICopilotCapability, KnowledgeLookupCopilotCapability>();
        services.AddSingleton<ICopilotCapability, MortgageGuidanceCopilotCapability>();
        services.AddSingleton<ICopilotCapability, ApplicationProgressCopilotCapability>();
        services.AddSingleton<IMortgageCopilotOrchestrator, MortgageCopilotOrchestrator>();
        return services;
    }

    public static IServiceCollection AddDevelopmentSampleApplication(
        this IServiceCollection services,
        IWebHostEnvironment environment)
    {
        if (environment.IsDevelopment())
        {
            services.AddSingleton<ISampleApplicationService, SampleApplicationService>();
        }

        return services;
    }
}
