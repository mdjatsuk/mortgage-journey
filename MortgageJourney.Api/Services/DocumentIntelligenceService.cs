using System.Globalization;
using System.Text.Json;
using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed class DocumentIntelligenceService(
    ApplicationDocumentStore store,
    DocumentTextExtractor textExtractor,
    IApplicationToolService applicationTools,
    IApplicationService applicationService,
    IDocumentIntelligenceModelClient modelClient,
    TimeProvider timeProvider)
{
    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    public async Task<DocumentOperationResult<DocumentMetadataResponse>> UploadAsync(
        Guid applicationId,
        string ownerUserId,
        string contentType,
        long sizeBytes,
        Stream content,
        CancellationToken cancellationToken)
    {
        if (!applicationTools.IsOwnedBy(applicationId, ownerUserId))
            return NotFound<DocumentMetadataResponse>();

        if (sizeBytes is <= 0 or > DocumentTextExtractor.MaximumUploadBytes)
        {
            return Error<DocumentMetadataResponse>(
                "DOCUMENT_SIZE_INVALID",
                "The document must be between 1 byte and 5 MB.",
                StatusCodes.Status413PayloadTooLarge);
        }

        try
        {
            using var buffer = new MemoryStream((int)Math.Min(
                sizeBytes,
                DocumentTextExtractor.MaximumUploadBytes));
            var chunk = new byte[81920];
            int read;
            while ((read = await content.ReadAsync(chunk, cancellationToken)) > 0)
            {
                if (buffer.Length + read > DocumentTextExtractor.MaximumUploadBytes)
                {
                    return Error<DocumentMetadataResponse>(
                        "DOCUMENT_SIZE_INVALID",
                        "The document must be between 1 byte and 5 MB.",
                        StatusCodes.Status413PayloadTooLarge);
                }

                await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
            }

            if (buffer.Length != sizeBytes)
                return Error<DocumentMetadataResponse>(
                    "DOCUMENT_SIZE_INVALID",
                    "The document size did not match its uploaded content.",
                    StatusCodes.Status422UnprocessableEntity);

            var extracted = textExtractor.Extract(contentType, buffer.ToArray());
            var metadata = store.Create(
                applicationId,
                extracted,
                sizeBytes,
                timeProvider.GetUtcNow());
            return new DocumentOperationResult<DocumentMetadataResponse>(metadata);
        }
        catch (DocumentInputException exception)
        {
            return Error<DocumentMetadataResponse>(
                exception.Code,
                exception.Message,
                exception.Code == "DOCUMENT_SIZE_INVALID" ||
                exception.Code == "DOCUMENT_TOO_COMPLEX"
                    ? StatusCodes.Status413PayloadTooLarge
                    : StatusCodes.Status422UnprocessableEntity);
        }
    }

    public DocumentOperationResult<IReadOnlyList<DocumentMetadataResponse>> List(
        Guid applicationId,
        string ownerUserId)
    {
        if (!applicationTools.IsOwnedBy(applicationId, ownerUserId))
            return NotFound<IReadOnlyList<DocumentMetadataResponse>>();

        return new DocumentOperationResult<IReadOnlyList<DocumentMetadataResponse>>(
            store.List(applicationId));
    }

    public DocumentOperationResult<ApplicationDocumentDetailResponse> Get(
        Guid applicationId,
        Guid documentId,
        string ownerUserId)
    {
        if (!applicationTools.IsOwnedBy(applicationId, ownerUserId))
            return NotFound<ApplicationDocumentDetailResponse>();

        var metadata = store.GetMetadata(applicationId, documentId);
        if (metadata is null)
            return NotFound<ApplicationDocumentDetailResponse>();

        var analysis = store.GetAnalysis(applicationId, documentId);
        return new DocumentOperationResult<ApplicationDocumentDetailResponse>(
            new ApplicationDocumentDetailResponse(metadata, analysis));
    }

    public async Task<DocumentOperationResult<DocumentAnalysisResponse>> AnalyzeAsync(
        Guid applicationId,
        Guid documentId,
        string ownerUserId,
        CancellationToken cancellationToken)
    {
        if (!applicationTools.IsOwnedBy(applicationId, ownerUserId))
            return NotFound<DocumentAnalysisResponse>();

        var start = store.StartAnalysis(applicationId, documentId);
        if (start is null)
            return NotFound<DocumentAnalysisResponse>();
        if (start.ExistingAnalysis is not null)
            return new DocumentOperationResult<DocumentAnalysisResponse>(start.ExistingAnalysis);
        if (start.ExtractedText is null)
        {
            return Error<DocumentAnalysisResponse>(
                "DOCUMENT_ANALYSIS_IN_PROGRESS",
                "Document analysis is already in progress or unavailable.",
                StatusCodes.Status409Conflict);
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(60));
            var providerOutput = await modelClient.AnalyzeAsync(start.ExtractedText, timeout.Token);
            var extracted = ParseModelOutput(providerOutput);
            var application = applicationService.GetApplication(applicationId)!;
            var result = CreateAnalysis(documentId, start.ExtractedText, extracted, application);
            store.CompleteAnalysis(
                documentId,
                result,
                result.AnalysisStatus == "unsupported_document"
                    ? "unsupported_document"
                    : "analyzed");
            return new DocumentOperationResult<DocumentAnalysisResponse>(result);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            store.FailAnalysis(documentId);
            return Error<DocumentAnalysisResponse>(
                "DOCUMENT_AI_TIMEOUT",
                "Document analysis timed out. Upload the document again to retry.",
                StatusCodes.Status504GatewayTimeout);
        }
        catch (DocumentIntelligenceProviderException exception)
        {
            store.FailAnalysis(documentId);
            return Error<DocumentAnalysisResponse>(
                exception.ErrorCode,
                exception.Message,
                exception.HttpStatusCode);
        }
        catch (JsonException)
        {
            store.FailAnalysis(documentId);
            return Error<DocumentAnalysisResponse>(
                "DOCUMENT_AI_INVALID_RESPONSE",
                "Document analysis returned an invalid response.",
                StatusCodes.Status502BadGateway);
        }
    }

    private static DocumentAnalysisResponse CreateAnalysis(
        Guid documentId,
        string sourceText,
        DocumentIntelligenceModelOutput output,
        MortgageApplication application)
    {
        var documentType = output.DocumentType?.Trim().ToLowerInvariant();
        if (documentType is not ("payslip" or "employment_confirmation" or "other" or "unknown"))
            throw new DocumentIntelligenceProviderException(
                "DOCUMENT_AI_INVALID_RESPONSE",
                "Document analysis returned an unsupported result.",
                StatusCodes.Status502BadGateway);

        if (documentType is "other" or "unknown")
        {
            return new DocumentAnalysisResponse(
                documentId,
                documentType,
                "unsupported_document",
                EmptyFields(),
                [],
                [],
                ["This document type is not supported for extraction."]);
        }

        var employeeName = CreateField(
            output.EmployeeName,
            output.EmployeeNameEvidence,
            sourceText);
        var employerName = CreateField(
            output.EmployerName,
            output.EmployerNameEvidence,
            sourceText);
        var documentPeriod = CreateField(
            output.DocumentPeriod,
            output.DocumentPeriodEvidence,
            sourceText);
        var incomeReliable = output.NetIncomeAmount is >= 0 &&
                             !string.IsNullOrWhiteSpace(output.NetIncomeCurrency) &&
                             !string.IsNullOrWhiteSpace(output.NetIncomePeriod) &&
                             IncomeEvidenceSupports(
                                 output.NetIncomeEvidence,
                                 output.NetIncomeAmount.Value,
                                 output.NetIncomeCurrency,
                                 output.NetIncomePeriod,
                                 sourceText);
        var income = new DocumentExtractedIncome(
            output.NetIncomeAmount,
            output.NetIncomeCurrency?.Trim().ToUpperInvariant(),
            output.NetIncomePeriod?.Trim().ToLowerInvariant(),
            SafeEvidence(output.NetIncomeEvidence, sourceText),
            incomeReliable);
        var extractedFields = new DocumentExtractedFields(
            employeeName,
            employerName,
            documentPeriod,
            income);

        var comparisons = new List<DocumentFieldComparison>
        {
            CompareEmployeeName(employeeName, application),
            CompareMonthlyIncome(income, application.EmploymentInfo.MonthlyNetIncome)
        };
        var suggestions = CreateSuggestions(employeeName, income, application);
        var warnings = new List<string>
        {
            "AI-extracted information is not verified evidence and does not represent a bank decision."
        };
        if (!employeeName.IsReliable || !employerName.IsReliable ||
            !documentPeriod.IsReliable || !income.IsReliable)
        {
            warnings.Add("Some fields are missing, uncertain, or lack verifiable source evidence.");
        }

        return new DocumentAnalysisResponse(
            documentId,
            documentType,
            "completed",
            extractedFields,
            comparisons,
            suggestions,
            warnings);
    }

    private static DocumentIntelligenceModelOutput ParseModelOutput(string json)
    {
        using var document = JsonDocument.Parse(
            json,
            new JsonDocumentOptions { MaxDepth = 8 });
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new JsonException("Structured extraction must be a JSON object.");

        var expectedProperties = new HashSet<string>(
            [
                "documentType",
                "employeeName",
                "employeeNameEvidence",
                "employerName",
                "employerNameEvidence",
                "documentPeriod",
                "documentPeriodEvidence",
                "netIncomeAmount",
                "netIncomeCurrency",
                "netIncomePeriod",
                "netIncomeEvidence"
            ],
            StringComparer.Ordinal);
        var properties = document.RootElement.EnumerateObject().ToArray();
        if (properties.Length != expectedProperties.Count ||
            properties.Any(property => !expectedProperties.Remove(property.Name)) ||
            expectedProperties.Count != 0)
        {
            throw new JsonException("Structured extraction did not match the expected schema.");
        }

        foreach (var property in properties)
        {
            var validKind = property.Name == "netIncomeAmount"
                ? property.Value.ValueKind is JsonValueKind.Number or JsonValueKind.Null
                : property.Value.ValueKind is JsonValueKind.String or JsonValueKind.Null;
            if (!validKind)
                throw new JsonException("Structured extraction contained an invalid field type.");
        }

        return JsonSerializer.Deserialize<DocumentIntelligenceModelOutput>(json, JsonOptions)
               ?? throw new JsonException("Structured extraction was empty.");
    }

    private static DocumentExtractedFields EmptyFields() =>
        new(
            new DocumentExtractedField(null, null, false),
            new DocumentExtractedField(null, null, false),
            new DocumentExtractedField(null, null, false),
            new DocumentExtractedIncome(null, null, null, null, false));

    private static DocumentExtractedField CreateField(
        string? value,
        string? evidence,
        string sourceText)
    {
        var normalizedValue = NormalizeOptional(value);
        var safeEvidence = SafeEvidence(evidence, sourceText);
        return new DocumentExtractedField(
            normalizedValue,
            safeEvidence,
            normalizedValue is not null &&
            safeEvidence is not null &&
            NormalizeForComparison(safeEvidence).Contains(
                NormalizeForComparison(normalizedValue),
                StringComparison.Ordinal));
    }

    private static string? SafeEvidence(string? evidence, string sourceText) =>
        !string.IsNullOrWhiteSpace(evidence) &&
        sourceText.Contains(evidence, StringComparison.OrdinalIgnoreCase)
            ? evidence.Trim()
            : null;

    private static bool IncomeEvidenceSupports(
        string? evidence,
        decimal amount,
        string currency,
        string period,
        string sourceText)
    {
        var safeEvidence = SafeEvidence(evidence, sourceText);
        if (safeEvidence is null)
            return false;

        var normalizedAmount = amount.ToString("0.############################", CultureInfo.InvariantCulture);
        var digits = string.Concat(normalizedAmount.Where(char.IsDigit));
        var evidenceDigits = string.Concat(safeEvidence.Where(char.IsDigit));
        return digits.Length > 0 &&
               evidenceDigits.Contains(digits, StringComparison.Ordinal) &&
               safeEvidence.Contains(currency, StringComparison.OrdinalIgnoreCase) &&
               safeEvidence.Contains(period, StringComparison.OrdinalIgnoreCase);
    }

    private static DocumentFieldComparison CompareEmployeeName(
        DocumentExtractedField extracted,
        MortgageApplication application)
    {
        if (!extracted.IsReliable)
            return new(
                "personalInfo",
                "inconclusive",
                JoinName(application.PersonalInfo.FirstName, application.PersonalInfo.LastName),
                extracted.Value,
                "A reliable employee name could not be extracted.");

        var applicationName = JoinName(
            application.PersonalInfo.FirstName,
            application.PersonalInfo.LastName);
        if (applicationName is null)
            return new(
                "personalInfo",
                "application_value_missing",
                null,
                extracted.Value,
                "The application does not contain a name to compare.");

        var matches = string.Equals(
            NormalizeForComparison(applicationName),
            NormalizeForComparison(extracted.Value!),
            StringComparison.OrdinalIgnoreCase);
        return new(
            "personalInfo",
            matches ? "match" : "mismatch",
            applicationName,
            extracted.Value,
            matches ? "Names match after whitespace and case normalization." : "Names differ.");
    }

    private static DocumentFieldComparison CompareMonthlyIncome(
        DocumentExtractedIncome income,
        decimal? applicationIncome)
    {
        if (!income.IsReliable)
            return new(
                "employmentInfo.monthlyNetIncome",
                "inconclusive",
                applicationIncome?.ToString(CultureInfo.InvariantCulture),
                income.Amount?.ToString(CultureInfo.InvariantCulture),
                "A reliable net income amount could not be extracted.");

        if (!string.Equals(income.Period, "monthly", StringComparison.OrdinalIgnoreCase))
        {
            return new(
                "employmentInfo.monthlyNetIncome",
                "period_mismatch",
                applicationIncome?.ToString(CultureInfo.InvariantCulture),
                income.Amount?.ToString(CultureInfo.InvariantCulture),
                "Income is compared only when the document explicitly states a monthly period.");
        }

        if (!string.Equals(income.Currency, "EUR", StringComparison.OrdinalIgnoreCase))
        {
            return new(
                "employmentInfo.monthlyNetIncome",
                "currency_mismatch",
                applicationIncome?.ToString(CultureInfo.InvariantCulture),
                $"{income.Amount?.ToString(CultureInfo.InvariantCulture)} {income.Currency}",
                "Income is compared only when the document explicitly states EUR.");
        }

        if (applicationIncome is null)
        {
            return new(
                "employmentInfo.monthlyNetIncome",
                "application_value_missing",
                null,
                income.Amount?.ToString(CultureInfo.InvariantCulture),
                "The application does not contain a monthly net income to compare.");
        }

        var matches = applicationIncome.Value == income.Amount;
        return new(
            "employmentInfo.monthlyNetIncome",
            matches ? "match" : "mismatch",
            applicationIncome.Value.ToString(CultureInfo.InvariantCulture),
            income.Amount?.ToString(CultureInfo.InvariantCulture),
            matches ? "Monthly EUR amounts match." : "Monthly EUR amounts differ.");
    }

    private static IReadOnlyList<DocumentSuggestedChange> CreateSuggestions(
        DocumentExtractedField employeeName,
        DocumentExtractedIncome income,
        MortgageApplication application)
    {
        var suggestions = new List<DocumentSuggestedChange>();
        if (employeeName.IsReliable &&
            !string.Equals(
                NormalizeForComparison(JoinName(
                    application.PersonalInfo.FirstName,
                    application.PersonalInfo.LastName) ?? string.Empty),
                NormalizeForComparison(employeeName.Value!),
                StringComparison.OrdinalIgnoreCase))
        {
            var nameParts = employeeName.Value!.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (nameParts.Length >= 2)
            {
                var suggestedFirstName = nameParts[0];
                var suggestedLastName = string.Join(' ', nameParts.Skip(1));
                AddNameSuggestion(
                    suggestions,
                    "personalInfo.firstName",
                    application.PersonalInfo.FirstName,
                    suggestedFirstName);
                AddNameSuggestion(
                    suggestions,
                    "personalInfo.lastName",
                    application.PersonalInfo.LastName,
                    suggestedLastName);
            }
        }

        if (income.IsReliable &&
            income.Period == "monthly" &&
            income.Currency == "EUR" &&
            income.Amount is not null &&
            application.EmploymentInfo.MonthlyNetIncome != income.Amount)
        {
            suggestions.Add(new DocumentSuggestedChange(
                "employmentInfo.monthlyNetIncome",
                application.EmploymentInfo.MonthlyNetIncome?.ToString(CultureInfo.InvariantCulture) ?? "",
                income.Amount.Value.ToString(CultureInfo.InvariantCulture),
                "The document states a reliable monthly EUR amount. Review it before updating the application."));
        }

        return suggestions;
    }

    private static void AddNameSuggestion(
        ICollection<DocumentSuggestedChange> suggestions,
        string path,
        string? current,
        string suggested) =>
        suggestions.Add(new DocumentSuggestedChange(
            path,
            current ?? "",
            suggested,
            "The name is extracted from the document. Review it before updating the application."));

    private static string? JoinName(string? first, string? last)
    {
        var joined = string.Join(' ', new[] { first, last }
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!.Trim()));
        return joined.Length == 0 ? null : joined;
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string NormalizeForComparison(string value) =>
        string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .ToUpperInvariant();

    private static DocumentOperationResult<T> NotFound<T>()
        where T : class =>
        Error<T>("APPLICATION_NOT_FOUND", "Application or document was not found.", StatusCodes.Status404NotFound);

    private static DocumentOperationResult<T> Error<T>(
        string code,
        string message,
        int status)
        where T : class =>
        new(null, code, message, status);
}

public sealed record ApplicationDocumentDetailResponse(
    DocumentMetadataResponse Metadata,
    DocumentAnalysisResponse? Analysis);
