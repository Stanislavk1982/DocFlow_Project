using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace DocFlow.Documents.Api.Persistence;

/// <summary>
/// datetime2 does not store DateTimeKind, so EF reads values back as Unspecified and
/// JSON serializes them without "Z". All our DateTime values are UTC: mark them as such on read.
/// </summary>
public sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    toDb => toDb.ToUniversalTime(),
    fromDb => DateTime.SpecifyKind(fromDb, DateTimeKind.Utc));
