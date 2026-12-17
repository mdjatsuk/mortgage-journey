using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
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
        var application = applicationTools.GetApplicationState(applicationId, ownerUserId);
        if (application is null)
            return NotFound<DocumentMetadataResponse>();
        if (application.Status == ApplicationStatus.Submitted)
            return Error<DocumentMetadataResponse>(
                "INVALID_SUBMISSION_STATE",
                "Documents cannot be added after application submission.",
                StatusCodes.Status409Conflict);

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
        var currentApplication = applicationTools.GetApplicationState(applicationId, ownerUserId);
        if (currentApplication is null)
            return NotFound<DocumentAnalysisResponse>();
        if (currentApplication.Status == ApplicationStatus.Submitted)
            return Error<DocumentAnalysisResponse>(
                "INVALID_SUBMISSION_STATE",
                "Document analysis cannot be changed after application submission.",
                StatusCodes.Status409Conflict);

        var start = store.StartAnalysis(applicationId, documentId);
        if (start is null)
            return NotFound<DocumentAnalysisResponse>();
        if (start.ExistingAnalysis is not null)
        {
            // AI extraction is cached, but comparisons must use CURRENT application
            // data after the applicant corrects a typo or updates the income.
            // Re-checking must never trust the document to change the applicant's identity.
            var application = applicationService.GetApplication(applicationId);
            if (application is null)
                return NotFound<DocumentAnalysisResponse>();

            var existing = start.ExistingAnalysis;
            if (existing.AnalysisStatus == "unsupported_document")
                return new DocumentOperationResult<DocumentAnalysisResponse>(existing);

            var isEstonian = existing.Warnings.Any(warning =>
                warning.StartsWith("Tehisintellekti abil eraldatud", StringComparison.Ordinal));
            var refreshed = CompareExtractedFields(
                documentId,
                existing.DocumentType,
                existing.ExtractedFields,
                application,
                isEstonian);
            store.UpdateComparison(applicationId, documentId, refreshed);
            return new DocumentOperationResult<DocumentAnalysisResponse>(refreshed);
        }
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
            var application = applicationService.GetApplication(applicationId);
            if (application is null)
            {
                store.FailAnalysis(documentId);
                return NotFound<DocumentAnalysisResponse>();
            }
            if (application.Status == ApplicationStatus.Submitted)
            {
                store.FailAnalysis(documentId);
                return Error<DocumentAnalysisResponse>(
                    "INVALID_SUBMISSION_STATE",
                    "Document analysis cannot be changed after application submission.",
                    StatusCodes.Status409Conflict);
            }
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
        var isEstonian = IsEstonianDocument(sourceText);
        var incomeReliable = output.NetIncomeAmount is >= 0 &&
                             !string.IsNullOrWhiteSpace(output.NetIncomeCurrency) &&
                             !string.IsNullOrWhiteSpace(output.NetIncomePeriod) &&
                             IncomeEvidenceSupports(
                                 output.NetIncomeEvidence,
                                 output.NetIncomeAmount.Value,
                                 sourceText);
        var income = new DocumentExtractedIncome(
            output.NetIncomeAmount,
            output.NetIncomeCurrency,
            output.NetIncomePeriod,
            SafeEvidence(output.NetIncomeEvidence, sourceText),
            incomeReliable);
        var extractedFields = new DocumentExtractedFields(
            employeeName,
            employerName,
            documentPeriod,
            income);

        return CompareExtractedFields(documentId, documentType, extractedFields, application, isEstonian);
    }

    private static DocumentAnalysisResponse CompareExtractedFields(
        Guid documentId,
        string documentType,
        DocumentExtractedFields extractedFields,
        MortgageApplication application,
        bool isEstonian)
    {
        var employeeName = extractedFields.EmployeeName;
        var employerName = extractedFields.EmployerName;
        var documentPeriod = extractedFields.DocumentPeriod;
        var income = extractedFields.NetIncome;
        var comparisons = new List<DocumentFieldComparison>
        {
            CompareEmployeeName(employeeName, application, isEstonian),
            CompareMonthlyIncome(income, application.EmploymentInfo.MonthlyNetIncome, isEstonian)
        };
        var applicationName = JoinName(
            application.PersonalInfo.FirstName,
            application.PersonalInfo.LastName);
        var hasCompleteApplicationName =
            !string.IsNullOrWhiteSpace(application.PersonalInfo.FirstName) &&
            !string.IsNullOrWhiteSpace(application.PersonalInfo.LastName);
        var identityMatches = hasCompleteApplicationName &&
                              employeeName.IsReliable &&
                              string.Equals(
                                  NormalizeForComparison(applicationName!),
                                  NormalizeForComparison(employeeName.Value!),
                                  StringComparison.OrdinalIgnoreCase);
        var identityMismatch = hasCompleteApplicationName &&
                               employeeName.IsReliable &&
                               !identityMatches;
        var suggestions = identityMatches
            ? CreateSuggestions(income, application, isEstonian)
            : [];
        var warnings = new List<string>
        {
            isEstonian
                ? "Tehisintellekti abil eraldatud teave ei ole kontrollitud tõend ega panga otsus."
                : "AI-extracted information is not verified evidence and does not represent a bank decision."
        };
        if (identityMismatch)
        {
            warnings.Add(isEstonian
                ? "Dokumendil olev nimi ei ühti taotluse täieliku nimega. Kontrollige isikusamasust; selle dokumendi põhjal ei pakuta taotleja andmete ega sissetuleku muutmist."
                : "The name on the document does not match the complete application name. Resolve the identity mismatch; no applicant or income changes are suggested from this document.");
        }
        else if (!hasCompleteApplicationName || !employeeName.IsReliable)
        {
            warnings.Add(isEstonian
                ? "Taotleja isikusamasust ei saanud olemasoleva teabe põhjal kinnitada; sissetuleku muutmise ettepanekuid ei tehta."
                : "Applicant identity could not be confirmed from the available information; no income changes are suggested.");
        }
        if (!employeeName.IsReliable || !employerName.IsReliable ||
            !documentPeriod.IsReliable || !income.IsReliable)
        {
            warnings.Add(isEstonian
                ? "Mõned väljad puuduvad, on ebakindlad või neil puudub kontrollitav allikaviide."
                : "Some fields are missing, uncertain, or lack verifiable source evidence.");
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
        string sourceText)
    {
        var safeEvidence = SafeEvidence(evidence, sourceText);
        if (safeEvidence is null)
            return false;

        var normalizedAmount = amount.ToString("0.############################", CultureInfo.InvariantCulture);
        return Regex.IsMatch(
            safeEvidence,
            $@"(?<![\d]){Regex.Escape(normalizedAmount)}(?![\d])",
            RegexOptions.CultureInvariant);
    }

    private static DocumentFieldComparison CompareEmployeeName(
        DocumentExtractedField extracted,
        MortgageApplication application,
        bool isEstonian)
    {
        if (!extracted.IsReliable)
            return new(
                "personalInfo",
                "inconclusive",
                JoinName(application.PersonalInfo.FirstName, application.PersonalInfo.LastName),
                extracted.Value,
                isEstonian
                    ? "Dokumendilt ei õnnestunud usaldusväärset töötaja nime tuvastada."
                    : "A reliable employee name could not be extracted.");

        var applicationName = JoinName(
            application.PersonalInfo.FirstName,
            application.PersonalInfo.LastName);
        if (applicationName is null)
            return new(
                "personalInfo",
                "application_value_missing",
                null,
                extracted.Value,
                isEstonian
                    ? "Taotluses puudub võrdluseks täielik nimi."
                    : "The application does not contain a complete name to compare.");

        var matches = string.Equals(
            NormalizeForComparison(applicationName),
            NormalizeForComparison(extracted.Value!),
            StringComparison.OrdinalIgnoreCase);
        return new(
            "personalInfo",
            matches ? "match" : "mismatch",
            applicationName,
            extracted.Value,
            matches
                ? isEstonian
                    ? "Dokumendil olev nimi ühtib taotluse nimega."
                    : "Names match after whitespace and case normalization."
                : isEstonian
                    ? $"Dokumendil olev nimi „{extracted.Value}” ei ühti taotluse nimega „{applicationName}”."
                    : $"The document name “{extracted.Value}” does not match the application name “{applicationName}”.");
    }

    private static DocumentFieldComparison CompareMonthlyIncome(
        DocumentExtractedIncome income,
        decimal? applicationIncome,
        bool isEstonian)
    {
        if (!income.IsReliable)
            return new(
                "employmentInfo.monthlyNetIncome",
                "inconclusive",
                applicationIncome?.ToString(CultureInfo.InvariantCulture),
                income.Amount?.ToString(CultureInfo.InvariantCulture),
                isEstonian
                    ? "Usaldusväärset netosissetuleku väärtust ei õnnestunud dokumendilt tuvastada."
                    : "A reliable net income amount could not be extracted.");

        var currency = NormalizeCurrency(income.Currency);
        if (currency is null)
        {
            return IncomeInconclusive(
                income,
                applicationIncome,
                isEstonian
                    ? "Valuuta tähistus puudub või on mitmetähenduslik; väärtusi ei võrreldud."
                    : "The currency is missing or ambiguous; values were not compared.");
        }

        var period = NormalizePeriod(income.Period);
        if (period == IncomePeriod.Unknown)
        {
            return IncomeInconclusive(
                income,
                applicationIncome,
                isEstonian
                    ? "Sissetuleku periood puudub või on mitmetähenduslik; seda ei käsitletud kuusissetulekuna."
                    : "The income period is missing or ambiguous; it was not treated as monthly.");
        }

        if (period != IncomePeriod.Monthly)
        {
            return new(
                "employmentInfo.monthlyNetIncome",
                "period_mismatch",
                applicationIncome?.ToString(CultureInfo.InvariantCulture),
                income.Amount?.ToString(CultureInfo.InvariantCulture),
                isEstonian
                    ? $"Dokumendi periood „{income.Period}” ei ole kuupõhine; nädalast ega aastast summat ei teisendatud kuusissetulekuks."
                    : $"The document period “{income.Period}” is not monthly; weekly or annual income was not converted.");
        }

        if (currency != "EUR")
        {
            return new(
                "employmentInfo.monthlyNetIncome",
                "currency_mismatch",
                applicationIncome?.ToString(CultureInfo.InvariantCulture),
                $"{income.Amount?.ToString(CultureInfo.InvariantCulture)} {income.Currency}",
                isEstonian
                    ? $"Dokumendil olev valuuta „{income.Currency}” ei ole euro; summasid ei võrreldud."
                    : $"The document currency “{income.Currency}” is not EUR; amounts were not compared.");
        }

        if (applicationIncome is null)
        {
            return new(
                "employmentInfo.monthlyNetIncome",
                "application_value_missing",
                null,
                income.Amount?.ToString(CultureInfo.InvariantCulture),
                isEstonian
                    ? "Taotluses puudub võrdluseks kuine netosissetulek."
                    : "The application does not contain a monthly net income to compare.");
        }

        var matches = applicationIncome.Value == income.Amount;
        var difference = Math.Abs(applicationIncome.Value - income.Amount!.Value);
        var direction = income.Amount < applicationIncome.Value
            ? isEstonian ? "väiksem" : "lower"
            : isEstonian ? "suurem" : "higher";
        return new(
            "employmentInfo.monthlyNetIncome",
            matches ? "match" : "mismatch",
            applicationIncome.Value.ToString(CultureInfo.InvariantCulture),
            income.Amount?.ToString(CultureInfo.InvariantCulture),
            matches
                ? isEstonian
                    ? "Dokumendil ja taotluses esitatud kuised euro summad ühtivad."
                    : "Monthly EUR amounts match."
                : isEstonian
                    ? $"Dokumendis märgitud kuine netosissetulek on taotluses märgitust {difference.ToString("0.##", CultureInfo.InvariantCulture)} EUR {direction}."
                    : $"The document's monthly net income is {difference.ToString("0.##", CultureInfo.InvariantCulture)} EUR {direction} than the application value.");
    }

    private static IReadOnlyList<DocumentSuggestedChange> CreateSuggestions(
        DocumentExtractedIncome income,
        MortgageApplication application,
        bool isEstonian)
    {
        var suggestions = new List<DocumentSuggestedChange>();
        if (income.IsReliable &&
            NormalizePeriod(income.Period) == IncomePeriod.Monthly &&
            NormalizeCurrency(income.Currency) == "EUR" &&
            income.Amount is not null &&
            application.EmploymentInfo.MonthlyNetIncome != income.Amount)
        {
            suggestions.Add(new DocumentSuggestedChange(
                "employmentInfo.monthlyNetIncome",
                application.EmploymentInfo.MonthlyNetIncome?.ToString(CultureInfo.InvariantCulture) ?? "",
                income.Amount.Value.ToString(CultureInfo.InvariantCulture),
                isEstonian
                    ? "Dokumendil on esitatud usaldusväärne kuine euro summa. Vaadake see enne taotluse muutmist üle."
                    : "The document states a reliable monthly EUR amount. Review it before updating the application."));
        }

        return suggestions;
    }

    private static DocumentFieldComparison IncomeInconclusive(
        DocumentExtractedIncome income,
        decimal? applicationIncome,
        string explanation) =>
        new(
            "employmentInfo.monthlyNetIncome",
            "inconclusive",
            applicationIncome?.ToString(CultureInfo.InvariantCulture),
            income.Amount?.ToString(CultureInfo.InvariantCulture),
            explanation);

    private static string? NormalizeCurrency(string? currency)
    {
        if (string.IsNullOrWhiteSpace(currency))
            return null;

        var value = currency.Trim().TrimEnd('.', ',').ToLowerInvariant();
        if (value is "€" or "eur" or "euro" or "euros" or "eurot" or "eurodes")
            return "EUR";

        return Regex.IsMatch(value, "^[a-z]{3}$", RegexOptions.CultureInvariant)
            ? value.ToUpperInvariant()
            : null;
    }

    private static IncomePeriod NormalizePeriod(string? period)
    {
        if (string.IsNullOrWhiteSpace(period))
            return IncomePeriod.Unknown;

        var value = string.Join(
            ' ',
            period.Trim().TrimEnd('.', ',')
                .ToLowerInvariant()
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (value is "monthly" or "month" or "per month" or "a month" or
            "kuus" or "kuu" or "igakuine" or "igakuiselt" or "kuupõhine" or "kuupõhiselt")
            return IncomePeriod.Monthly;

        if (value is "weekly" or "week" or "per week" or "a week" or
            "nädalas" or "nädal" or "iganädalane" or "iganädalaselt")
            return IncomePeriod.NonMonthly;

        if (value is "annual" or "annually" or "year" or "yearly" or "per year" or
            "a year" or "aastas" or "aasta" or "aastane" or "aastaselt")
            return IncomePeriod.NonMonthly;

        return IncomePeriod.Unknown;
    }

    private static bool IsEstonianDocument(string sourceText) =>
        Regex.IsMatch(
            sourceText,
            @"\b(netosissetulek|palgatõend|tööandja|töötaja|kuus|kuupõhine|nädalas|aastas)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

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

    private enum IncomePeriod
    {
        Unknown,
        Monthly,
        NonMonthly
    }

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
