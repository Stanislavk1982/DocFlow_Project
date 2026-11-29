using DocFlow.Contracts;
using DocFlow.Documents.Api.Persistence;
using MassTransit;

namespace DocFlow.Documents.Api.Consumers;

/// <summary>
/// Updates the document status when Processing.Worker reports success.
/// Queue: "document-processed". MassTransit creates a DI scope per message,
/// so the scoped DbContext can be injected directly.
/// </summary>
public class DocumentProcessedConsumer(
    DocumentsDbContext db,
    ILogger<DocumentProcessedConsumer> logger) : IConsumer<DocumentProcessed>
{
    public async Task Consume(ConsumeContext<DocumentProcessed> context)
    {
        var message = context.Message;

        var document = await db.Documents.FindAsync([message.DocumentId], context.CancellationToken);
        if (document is null)
        {
            // UNRELIABLE (phase 2): the message is acked and silently lost; only this log line remains.
            logger.LogWarning("DocumentProcessed for unknown document {DocumentId}, CorrelationId {CorrelationId}",
                message.DocumentId, message.CorrelationId);
            return;
        }

        // UNRELIABLE (phase 2): no idempotency, no transition guard, no concurrency token.
        // A duplicate or late event overwrites the state; without retry a transient SQL error
        // sends the message straight to "document-processed_error".
        document.MarkProcessed(message.PageCount, message.DetectedLanguage, message.ProcessedAtUtc);
        await db.SaveChangesAsync(context.CancellationToken);

        logger.LogInformation("Document {DocumentId} marked Processed, CorrelationId {CorrelationId}",
            message.DocumentId, message.CorrelationId);
    }
}
