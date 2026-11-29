using DocFlow.Documents.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DocFlow.Documents.Api.Persistence;

public class DocumentConfiguration : IEntityTypeConfiguration<Document>
{
    public void Configure(EntityTypeBuilder<Document> builder)
    {
        builder.ToTable("Documents");
        builder.HasKey(d => d.Id);

        // Id is generated in code (NewId, sequential for SQL Server), not by the database.
        builder.Property(d => d.Id).ValueGeneratedNever();

        builder.Property(d => d.FileName).HasMaxLength(Document.FileNameMaxLength).IsRequired();
        builder.Property(d => d.ContentType).HasMaxLength(Document.ContentTypeMaxLength).IsRequired();
        builder.Property(d => d.DetectedLanguage).HasMaxLength(Document.LanguageMaxLength);

        // Stored as text ("Processed"), readable in SQL and safe if enum values get reordered.
        builder.Property(d => d.Status).HasConversion<string>().HasMaxLength(20);

        // GET /documents sorts by upload time.
        builder.HasIndex(d => d.UploadedAtUtc);
    }
}
