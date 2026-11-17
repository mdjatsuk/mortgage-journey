using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MortgageJourney.Api.Services;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace MortgageJourney.Api.Tests;

public sealed class DocumentApiFactory : WebApplicationFactory<Program>
{
    public SyntheticDocumentModelClient Model { get; } = new();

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
            services.RemoveAll<IDocumentIntelligenceModelClient>();
            services.AddSingleton<IDocumentIntelligenceModelClient>(Model);
        });
    }
}

public sealed class SyntheticDocumentModelClient : IDocumentIntelligenceModelClient
{
    public string? LastDocumentText { get; private set; }
    public int AnalysisCallCount { get; private set; }

    public Task<string> AnalyzeAsync(
        string documentText,
        CancellationToken cancellationToken)
    {
        LastDocumentText = documentText;
        AnalysisCallCount++;
        if (documentText.Contains("PROVIDER_FAILURE", StringComparison.Ordinal))
        {
            throw new DocumentIntelligenceProviderException(
                "DOCUMENT_AI_UNAVAILABLE",
                "Document analysis is temporarily unavailable.",
                StatusCodes.Status503ServiceUnavailable);
        }

        if (documentText.Contains("MALFORMED_OUTPUT", StringComparison.Ordinal))
            return Task.FromResult("{not valid json");
        if (documentText.Contains("MISSING_REQUIRED_OUTPUT", StringComparison.Ordinal))
            return Task.FromResult("{\"documentType\":\"payslip\"}");

        var employmentConfirmation =
            documentText.Contains("tööandja kinnitab", StringComparison.OrdinalIgnoreCase) &&
            !documentText.Contains("väljamakstud", StringComparison.OrdinalIgnoreCase) &&
            !documentText.Contains("kinnipeetud", StringComparison.OrdinalIgnoreCase) &&
            !documentText.Contains("palgaleht", StringComparison.OrdinalIgnoreCase);
        var output = documentText.Contains("UNSUPPORTED_DOC", StringComparison.Ordinal)
            ? new DocumentIntelligenceModelOutput(
                "other", null, null, null, null, null, null, null, null, null, null)
            : new DocumentIntelligenceModelOutput(
                employmentConfirmation
                    ? "employment_confirmation"
                    : "payslip",
                documentText.Contains("NAME_MISSING", StringComparison.Ordinal)
                    ? null
                    : documentText.Contains("IDENTITY_MISMATCH", StringComparison.Ordinal)
                        ? "Mari Näidis"
                        : "Jane Doe",
                documentText.Contains("UNCERTAIN_EVIDENCE", StringComparison.Ordinal)
                    ? "evidence not in source"
                    : documentText.Contains("NAME_MISSING", StringComparison.Ordinal)
                        ? null
                        : documentText.Contains("IDENTITY_MISMATCH", StringComparison.Ordinal)
                            ? "Mari Näidis"
                            : "Jane Doe",
                "Fictional Employer",
                "Fictional Employer",
                "May 2026",
                "May 2026",
                documentText.Contains("ESTONIAN_EURO_KUUS", StringComparison.Ordinal) ||
                documentText.Contains("ESTONIAN_EUR_MONTHLY", StringComparison.Ordinal)
                    ? 2950m
                    : documentText.Contains("INCOME_4000", StringComparison.Ordinal) ? 4000m : 3500m,
                documentText.Contains("ESTONIAN_EURO_KUUS", StringComparison.Ordinal)
                    ? "€"
                    : documentText.Contains("ESTONIAN_EUR_MONTHLY", StringComparison.Ordinal) ? "EUR" : "EUR",
                documentText.Contains("ESTONIAN_EURO_KUUS", StringComparison.Ordinal)
                    ? "kuus"
                    : documentText.Contains("WEEKLY_INCOME", StringComparison.Ordinal)
                        ? "weekly"
                        : documentText.Contains("ANNUAL_INCOME", StringComparison.Ordinal)
                            ? "annual"
                            : documentText.Contains("UNKNOWN_PERIOD", StringComparison.Ordinal)
                                ? "per pay cycle"
                                : documentText.Contains("ESTONIAN_EUR_MONTHLY", StringComparison.Ordinal)
                                    ? "monthly"
                                    : "monthly",
                documentText.Contains("ESTONIAN_EURO_KUUS", StringComparison.Ordinal)
                    ? "2950 € kuus"
                    : documentText.Contains("ESTONIAN_EUR_MONTHLY", StringComparison.Ordinal)
                        ? "2950 EUR monthly"
                        : documentText.Contains("WEEKLY_INCOME", StringComparison.Ordinal)
                            ? "3500 EUR weekly"
                            : documentText.Contains("ANNUAL_INCOME", StringComparison.Ordinal)
                                ? "3500 EUR annual"
                                : documentText.Contains("UNKNOWN_PERIOD", StringComparison.Ordinal)
                                    ? "3500 EUR per pay cycle"
                                    : documentText.Contains("INCOME_4000", StringComparison.Ordinal)
                                        ? "4000 EUR monthly"
                                        : "3500 EUR monthly");
        return Task.FromResult(JsonSerializer.Serialize(output, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }
}

internal static class SyntheticPdf
{
    public static byte[] Create(string? text)
    {
        var builder = new PdfDocumentBuilder();
        var page = builder.AddPage(PageSize.A4);
        if (!string.IsNullOrEmpty(text))
        {
            var font = builder.AddStandard14Font(Standard14Font.Helvetica);
            page.AddText(text, 12, new PdfPoint(25, 700), font);
        }

        return builder.Build();
    }
}
