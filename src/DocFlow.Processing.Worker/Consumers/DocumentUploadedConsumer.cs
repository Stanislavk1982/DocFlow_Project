using DocFlow.Contracts;
using MassTransit;

namespace DocFlow.Processing.Worker.Consumers;

/// <summary>
/// Simulates document processing (page count, language detection) and publishes DocumentProcessed.
/// Queue: "document-uploaded" (name derived from the consumer type by the kebab-case formatter).
/// </summary>
public class DocumentUploadedConsumer(
    TimeProvider timeProvider,
    ILogger<DocumentUploadedConsumer> logger) : IConsumer<DocumentUploaded>
{
    private static readonly string[] Languages = ["en", "ru", "he"];

    public async Task Consume(ConsumeContext<DocumentUploaded> context)
    {
        var message = context.Message;

        logger.LogInformation("Processing document {DocumentId} ({FileName}), CorrelationId {CorrelationId}",
            message.DocumentId, message.FileName, message.CorrelationId);

        // Fake work. The token is cancelled on shutdown: the message is not acked and goes back to the queue.
        await Task.Delay(Random.Shared.Next(1000, 3000), context.CancellationToken);

        var pageCount = Random.Shared.Next(1, 50);
        var language = Languages[Random.Shared.Next(Languages.Length)];

        // UNRELIABLE (phase 2): RabbitMQ delivers at-least-once. If the worker dies after this
        // Publish but before the ack, the message is redelivered and processed again: a second
        // DocumentProcessed with different random values. Also, the event leaves immediately,
        // before the consumer has completed successfully (no outbox).
        await context.Publish(new DocumentProcessed(
            message.DocumentId,
            pageCount,
            language,
            message.CorrelationId,
            timeProvider.GetUtcNow().UtcDateTime));

        logger.LogInformation("Document {DocumentId} processed: {PageCount} pages, language {Language}",
            message.DocumentId, pageCount, language);
    }
}
