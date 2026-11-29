using DocFlow.Contracts;
using DocFlow.Documents.Api.Domain;
using DocFlow.Documents.Api.Models;
using DocFlow.Documents.Api.Persistence;
using MassTransit;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DocFlow.Documents.Api.Controllers;

[ApiController]
[Route("documents")]
public class DocumentsController(
    DocumentsDbContext db,
    IPublishEndpoint publishEndpoint,
    TimeProvider timeProvider,
    ILogger<DocumentsController> logger) : ControllerBase
{
    public const long MaxFileSizeBytes = 10 * 1024 * 1024;
    public const int MaxPageSize = 100;

    // Whole multipart request: the file plus some room for boundaries and headers.
    private const long MaxRequestSizeBytes = MaxFileSizeBytes + 64 * 1024;

    /// <summary>
    /// Accepts a file, stores its metadata with status Uploaded and publishes DocumentUploaded.
    /// Returns 202: the resource exists, processing happens asynchronously.
    /// </summary>
    [HttpPost]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxRequestSizeBytes)]
    [ProducesResponseType<DocumentResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Upload(IFormFile file, CancellationToken cancellationToken)
    {
        // Path.GetFileName drops any directory part a client might send ("..\..\x.pdf").
        var fileName = Path.GetFileName(file.FileName);
        var contentType = string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType;

        if (file.Length == 0)
            ModelState.AddModelError(nameof(file), "File is empty.");
        if (file.Length > MaxFileSizeBytes)
            ModelState.AddModelError(nameof(file), $"File is larger than {MaxFileSizeBytes / (1024 * 1024)} MB.");
        if (string.IsNullOrWhiteSpace(fileName) || fileName.Length > Document.FileNameMaxLength)
            ModelState.AddModelError(nameof(file), $"File name must be 1..{Document.FileNameMaxLength} characters.");
        if (contentType.Length > Document.ContentTypeMaxLength)
            ModelState.AddModelError(nameof(file), "Content type is too long.");
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        // Phase 1 stores metadata only; file content storage is out of scope.
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var document = Document.Upload(
            id: NewId.NextGuid(), // sequential GUID, friendly to SQL Server's clustered index
            fileName, contentType, file.Length,
            correlationId: NewId.NextGuid(),
            nowUtc: now);

        db.Documents.Add(document);
        await db.SaveChangesAsync(cancellationToken);

        // UNRELIABLE (dual write, fixed by the outbox in phase 2): the row is committed, but if the
        // process dies or RabbitMQ is down here, the event is never published and the document
        // stays Uploaded forever. CancellationToken.None: once saved, a client disconnect must not
        // cancel the publish.
        await publishEndpoint.Publish(
            new DocumentUploaded(document.Id, document.FileName, document.SizeBytes,
                document.ContentType, document.CorrelationId, document.UploadedAtUtc),
            CancellationToken.None);

        logger.LogInformation("Document {DocumentId} uploaded ({FileName}, {SizeBytes} bytes), CorrelationId {CorrelationId}",
            document.Id, document.FileName, document.SizeBytes, document.CorrelationId);

        return Accepted($"/documents/{document.Id}", DocumentResponse.FromEntity(document));
    }

    /// <summary>Latest documents first.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<DocumentResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List([FromQuery] int take = 50, CancellationToken cancellationToken = default)
    {
        if (take is < 1 or > MaxPageSize)
        {
            ModelState.AddModelError(nameof(take), $"take must be between 1 and {MaxPageSize}.");
            return ValidationProblem(ModelState);
        }

        // AsNoTracking: read-only query, no change tracking overhead.
        var documents = await db.Documents
            .AsNoTracking()
            .OrderByDescending(d => d.UploadedAtUtc)
            .Take(take)
            .ToListAsync(cancellationToken);

        return Ok(documents.Select(DocumentResponse.FromEntity).ToList());
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<DocumentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var document = await db.Documents
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

        return document is null
            ? Problem(statusCode: StatusCodes.Status404NotFound, title: $"Document {id} not found.")
            : Ok(DocumentResponse.FromEntity(document));
    }
}
