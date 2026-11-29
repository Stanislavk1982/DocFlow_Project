namespace DocFlow.Contracts;

/// <summary>
/// Event: Processing.Worker finished processing a document.
/// Published contract: do not change it, add a new message type instead.
/// </summary>
public record DocumentProcessed(
    Guid DocumentId,
    int PageCount,
    string DetectedLanguage,
    Guid CorrelationId,
    DateTime ProcessedAtUtc);
