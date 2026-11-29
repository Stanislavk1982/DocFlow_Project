namespace DocFlow.Documents.Api.Domain;

public enum DocumentStatus
{
    Uploaded,
    Processing, // set by a future DocumentProcessingStarted event (not used in phase 1)
    Processed,
    Failed,     // set in phase 2 (DocumentProcessingFailed)
}
