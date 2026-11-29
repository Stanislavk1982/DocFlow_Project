using DocFlow.Documents.Api.Domain;

namespace DocFlow.Documents.Api.Models;

/// <summary>API representation of a document. The entity is never returned directly.</summary>
public record DocumentResponse(
    Guid Id,
    string FileName,
    string ContentType,
    long SizeBytes,
    string Status,
    DateTime UploadedAtUtc,
    DateTime? ProcessedAtUtc,
    int? PageCount,
    string? DetectedLanguage)
{
    public static DocumentResponse FromEntity(Document d) => new(
        d.Id,
        d.FileName,
        d.ContentType,
        d.SizeBytes,
        d.Status.ToString(),
        d.UploadedAtUtc,
        d.ProcessedAtUtc,
        d.PageCount,
        d.DetectedLanguage);
}
