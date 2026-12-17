using MortgageJourney.Api.Dtos;

namespace MortgageJourney.Api.Services;

public sealed class ApplicationDocumentStore : IDisposable
{
    private static readonly TimeSpan PendingTextLifetime = TimeSpan.FromMinutes(15);
    private readonly object _syncRoot = new();
    private readonly Dictionary<Guid, StoredApplicationDocument> _documents = [];
    private readonly TimeProvider _timeProvider;
    private readonly ITimer _cleanupTimer;

    public ApplicationDocumentStore(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
        _cleanupTimer = timeProvider.CreateTimer(
            static state => ((ApplicationDocumentStore)state!).ExpirePendingText(),
            this,
            TimeSpan.FromMinutes(1),
            TimeSpan.FromMinutes(1));
    }

    public DocumentMetadataResponse Create(
        Guid applicationId,
        ExtractedDocumentText extracted,
        long sizeBytes,
        DateTimeOffset uploadedAt)
    {
        lock (_syncRoot)
        {
            RemoveExpiredText();
            var documentId = Guid.NewGuid();
            var document = new StoredApplicationDocument(
                documentId,
                applicationId,
                extracted.MediaType,
                sizeBytes,
                uploadedAt,
                extracted.Text);
            _documents.Add(documentId, document);
            return Metadata(document);
        }
    }

    public IReadOnlyList<DocumentMetadataResponse> List(Guid applicationId)
    {
        lock (_syncRoot)
        {
            RemoveExpiredText();
            if (!_documents.Values.Any(document => document.ApplicationId == applicationId))
                return [];

            return _documents.Values
                .Where(document => document.ApplicationId == applicationId)
                .OrderBy(document => document.UploadedAt)
                .Select(Metadata)
                .ToArray();
        }
    }

    public IReadOnlyList<ApplicationDocumentReviewData> ListForReview(Guid applicationId)
    {
        lock (_syncRoot)
        {
            RemoveExpiredText();
            return _documents.Values
                .Where(document => document.ApplicationId == applicationId)
                .OrderBy(document => document.UploadedAt)
                .Select(document => new ApplicationDocumentReviewData(
                    Metadata(document),
                    document.Analysis))
                .ToArray();
        }
    }

    public DocumentMetadataResponse? GetMetadata(Guid applicationId, Guid documentId)
    {
        lock (_syncRoot)
        {
            RemoveExpiredText();
            return _documents.TryGetValue(documentId, out var document) &&
                   document.ApplicationId == applicationId
                ? Metadata(document)
                : null;
        }
    }

    public DocumentAnalysisResponse? GetAnalysis(Guid applicationId, Guid documentId)
    {
        lock (_syncRoot)
        {
            RemoveExpiredText();
            return _documents.TryGetValue(documentId, out var document) &&
                   document.ApplicationId == applicationId
                ? document.Analysis
                : null;
        }
    }

    public DocumentAnalysisStart? StartAnalysis(Guid applicationId, Guid documentId)
    {
        lock (_syncRoot)
        {
            RemoveExpiredText();
            if (!_documents.TryGetValue(documentId, out var document) ||
                document.ApplicationId != applicationId)
            {
                return null;
            }

            if (document.Analysis is not null)
                return new DocumentAnalysisStart(document.Analysis, null);
            if (document.ProcessingStatus != "pending_analysis")
                return new DocumentAnalysisStart(null, null);

            document.ProcessingStatus = "analyzing";
            return new DocumentAnalysisStart(null, document.ExtractedText);
        }
    }

    public void CompleteAnalysis(
        Guid documentId,
        DocumentAnalysisResponse analysis,
        string processingStatus)
    {
        lock (_syncRoot)
        {
            if (_documents.TryGetValue(documentId, out var document))
            {
                document.Analysis = analysis;
                document.ProcessingStatus = processingStatus;
                document.ExtractedText = null;
            }
        }
    }

    public void UpdateComparison(
        Guid applicationId,
        Guid documentId,
        DocumentAnalysisResponse analysis)
    {
        lock (_syncRoot)
        {
            if (_documents.TryGetValue(documentId, out var document) &&
                document.ApplicationId == applicationId &&
                document.Analysis is not null)
            {
                document.Analysis = analysis;
            }
        }
    }

    public void FailAnalysis(Guid documentId)
    {
        lock (_syncRoot)
        {
            if (_documents.TryGetValue(documentId, out var document))
            {
                document.ProcessingStatus = "analysis_failed";
                document.ExtractedText = null;
            }
        }
    }

    private void RemoveExpiredText()
    {
        var now = _timeProvider.GetUtcNow();
        foreach (var document in _documents.Values)
        {
            if (document.ExtractedText is not null &&
                document.UploadedAt + PendingTextLifetime <= now)
            {
                document.ExtractedText = null;
                document.ProcessingStatus = "text_expired";
            }
        }
    }

    private void ExpirePendingText()
    {
        lock (_syncRoot)
            RemoveExpiredText();
    }

    public void Dispose() => _cleanupTimer.Dispose();

    private static DocumentMetadataResponse Metadata(StoredApplicationDocument document) =>
        new(
            document.DocumentId,
            document.ApplicationId,
            document.MediaType,
            document.SizeBytes,
            document.UploadedAt,
            document.ProcessingStatus);

    private sealed class StoredApplicationDocument(
        Guid documentId,
        Guid applicationId,
        string mediaType,
        long sizeBytes,
        DateTimeOffset uploadedAt,
        string? extractedText)
    {
        public Guid DocumentId { get; } = documentId;
        public Guid ApplicationId { get; } = applicationId;
        public string MediaType { get; } = mediaType;
        public long SizeBytes { get; } = sizeBytes;
        public DateTimeOffset UploadedAt { get; } = uploadedAt;
        public string? ExtractedText { get; set; } = extractedText;
        public string ProcessingStatus { get; set; } = "pending_analysis";
        public DocumentAnalysisResponse? Analysis { get; set; }
    }
}

public sealed record ApplicationDocumentReviewData(
    DocumentMetadataResponse Metadata,
    DocumentAnalysisResponse? Analysis);

public sealed record DocumentAnalysisStart(
    DocumentAnalysisResponse? ExistingAnalysis,
    string? ExtractedText);
