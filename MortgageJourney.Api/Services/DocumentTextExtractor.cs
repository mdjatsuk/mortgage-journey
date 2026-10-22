using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace MortgageJourney.Api.Services;

public sealed class DocumentTextExtractor
{
    public const int MaximumUploadBytes = 5 * 1024 * 1024;
    private const int MaximumPdfPages = 50;
    private const int MaximumExtractedCharacters = 100_000;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public ExtractedDocumentText Extract(
        string contentType,
        ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is 0 or > MaximumUploadBytes)
            throw new DocumentInputException("DOCUMENT_SIZE_INVALID", "The document must be between 1 byte and 5 MB.");

        if (string.Equals(contentType, "application/pdf", StringComparison.OrdinalIgnoreCase))
        {
            if (!bytes.Span.StartsWith("%PDF-"u8))
                throw new DocumentInputException("DOCUMENT_FORMAT_INVALID", "The file does not have a valid PDF signature.");

            try
            {
                using var stream = new MemoryStream(bytes.ToArray(), writable: false);
                using var document = PdfDocument.Open(stream);
                if (document.NumberOfPages > MaximumPdfPages)
                {
                    throw new DocumentInputException(
                        "DOCUMENT_TOO_COMPLEX",
                        "PDF documents may not contain more than 50 pages.");
                }

                var text = new StringBuilder();
                foreach (var page in document.GetPages())
                {
                    text.AppendLine(ContentOrderTextExtractor.GetText(page));
                    if (text.Length > MaximumExtractedCharacters)
                    {
                        throw new DocumentInputException(
                            "DOCUMENT_TOO_COMPLEX",
                            "The extracted document text exceeds the supported limit.");
                    }
                }

                if (string.IsNullOrWhiteSpace(text.ToString()))
                {
                    throw new DocumentInputException(
                        "DOCUMENT_TEXT_UNAVAILABLE",
                        "The PDF contains no extractable text. Scanned documents are not supported.");
                }

                return new ExtractedDocumentText("application/pdf", text.ToString());
            }
            catch (DocumentInputException)
            {
                throw;
            }
            catch (Exception exception) when (
                exception is InvalidOperationException or ArgumentException or IOException or PdfDocumentFormatException)
            {
                throw new DocumentInputException(
                    "DOCUMENT_UNREADABLE",
                    "The PDF could not be read. Upload a text-based PDF.");
            }
        }

        if (!string.Equals(contentType, "text/plain", StringComparison.OrdinalIgnoreCase))
            throw new DocumentInputException("DOCUMENT_TYPE_UNSUPPORTED", "Only text-based PDF and UTF-8 TXT documents are supported.");

        if (bytes.Span.StartsWith("%PDF-"u8) || bytes.Span.Contains((byte)0))
            throw new DocumentInputException("DOCUMENT_FORMAT_INVALID", "The document content does not match UTF-8 plain text.");

        try
        {
            var text = StrictUtf8.GetString(bytes.Span);
            if (string.IsNullOrWhiteSpace(text))
                throw new DocumentInputException("DOCUMENT_TEXT_UNAVAILABLE", "The document contains no readable text.");
            if (text.Length > MaximumExtractedCharacters)
                throw new DocumentInputException("DOCUMENT_TOO_COMPLEX", "The extracted document text exceeds the supported limit.");
            return new ExtractedDocumentText("text/plain", text);
        }
        catch (DecoderFallbackException)
        {
            throw new DocumentInputException("DOCUMENT_FORMAT_INVALID", "TXT documents must contain valid UTF-8 text.");
        }
    }
}

public sealed record ExtractedDocumentText(string MediaType, string Text);

public sealed class DocumentInputException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
