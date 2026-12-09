using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Privacy;

namespace Spark.Infrastructure.Privacy;

/// <summary>Schema: DataSubjectRequests(Id pk, SubjectKey hashed, Kind, Status, timestamps). No personal data. Applied by assembly scan.</summary>
public sealed class DataSubjectConfiguration : IEntityTypeConfiguration<DataSubjectRequest>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DataSubjectRequest> b)
    {
        ArgumentNullException.ThrowIfNull(b);
        b.ToTable("DataSubjectRequests");
        b.HasKey(r => r.Id);
        b.Property(r => r.SubjectKey).HasMaxLength(64).IsRequired();
        b.HasIndex(r => r.SubjectKey);
    }
}
