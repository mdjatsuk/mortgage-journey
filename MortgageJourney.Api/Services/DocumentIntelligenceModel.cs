namespace MortgageJourney.Api.Services;

public sealed record DocumentIntelligenceModelOutput(
    string? DocumentType,
    string? EmployeeName,
    string? EmployeeNameEvidence,
    string? EmployerName,
    string? EmployerNameEvidence,
    string? DocumentPeriod,
    string? DocumentPeriodEvidence,
    decimal? NetIncomeAmount,
    string? NetIncomeCurrency,
    string? NetIncomePeriod,
    string? NetIncomeEvidence);

public interface IDocumentIntelligenceModelClient
{
    Task<string> AnalyzeAsync(
        string documentText,
        CancellationToken cancellationToken);
}

public sealed class DocumentIntelligenceProviderException(
    string errorCode,
    string message,
    int httpStatusCode) : Exception(message)
{
    public string ErrorCode { get; } = errorCode;
    public int HttpStatusCode { get; } = httpStatusCode;
}
