namespace DocFlow.Documents.Api.Domain;

/// <summary>
/// Uploaded document and its processing state. State changes only through methods,
/// so the rules for status transitions live in one place.
/// </summary>
public class Document
{
    public const int FileNameMaxLength = 260;
    public const int ContentTypeMaxLength = 100;
    public const int LanguageMaxLength = 10;

    // Required by EF Core to materialize entities from the database.
    private Document()
    {
        FileName = string.Empty;
        ContentType = string.Empty;
    }

    public Guid Id { get; private set; }
    public string FileName { get; private set; }
    public string ContentType { get; private set; }
    public long SizeBytes { get; private set; }
    public DocumentStatus Status { get; private set; }
    public Guid CorrelationId { get; private set; }
    public DateTime UploadedAtUtc { get; private set; }
    public DateTime? ProcessedAtUtc { get; private set; }
    public int? PageCount { get; private set; }
    public string? DetectedLanguage { get; private set; }

    public static Document Upload(
        Guid id, string fileName, string contentType, long sizeBytes, Guid correlationId, DateTime nowUtc) =>
        new()
        {
            Id = id,
            FileName = fileName,
            ContentType = contentType,
            SizeBytes = sizeBytes,
            CorrelationId = correlationId,
            UploadedAtUtc = nowUtc,
            Status = DocumentStatus.Uploaded,
        };

    // Phase 1: no transition guard and no concurrency token. A late or duplicate
    // event simply overwrites the state. Fixed in phase 2.
    public void MarkProcessed(int pageCount, string detectedLanguage, DateTime nowUtc)
    {
        Status = DocumentStatus.Processed;
        PageCount = pageCount;
        DetectedLanguage = detectedLanguage;
        ProcessedAtUtc = nowUtc;
    }
}
