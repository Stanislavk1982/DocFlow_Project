namespace DocFlow.Contracts;

/// <summary>
/// Event: a document was accepted by Documents.Api and is waiting for processing.
/// Published contract: do not change it, add a new message type instead.
/// </summary>
public record DocumentUploaded(
    Guid DocumentId,
    string FileName,
    long SizeBytes,
    string ContentType,
    Guid CorrelationId,
    DateTime UploadedAtUtc);
