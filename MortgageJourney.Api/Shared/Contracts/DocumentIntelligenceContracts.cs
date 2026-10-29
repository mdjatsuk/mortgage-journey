namespace MortgageJourney.Api.Dtos;

public sealed record DocumentMetadataResponse(
    Guid DocumentId,
    Guid ApplicationId,
    string MediaType,
    long SizeBytes,
    DateTimeOffset UploadedAt,
    string ProcessingStatus);

public sealed record DocumentExtractedField(
    string? Value,
    string? SourceEvidence,
    bool IsReliable);

public sealed record DocumentExtractedIncome(
    decimal? Amount,
    string? Currency,
    string? Period,
    string? SourceEvidence,
    bool IsReliable);

public sealed record DocumentExtractedFields(
    DocumentExtractedField EmployeeName,
    DocumentExtractedField EmployerName,
    DocumentExtractedField DocumentPeriod,
    DocumentExtractedIncome NetIncome);

public sealed record DocumentFieldComparison(
    string FieldPath,
    string Status,
    string? ApplicationValue,
    string? DocumentValue,
    string Explanation);

public sealed record DocumentSuggestedChange(
    string FieldPath,
    string CurrentValue,
    string SuggestedValue,
    string Reason);

public sealed record DocumentAnalysisResponse(
    Guid DocumentId,
    string DocumentType,
    string AnalysisStatus,
    DocumentExtractedFields ExtractedFields,
    IReadOnlyList<DocumentFieldComparison> ComparisonResults,
    IReadOnlyList<DocumentSuggestedChange> SuggestedChanges,
    IReadOnlyList<string> Warnings);

public sealed record DocumentOperationResult<T>(
    T? Value,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    int? HttpStatusCode = null)
    where T : class;
