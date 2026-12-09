using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spark.Domain.Plans;

namespace Spark.Infrastructure.Plans;

/// <summary>Schema: PackageSelections, at most one configuration per plan line; id lists are stored as comma-separated guids.</summary>
public sealed class PackageSelectionConfiguration : IEntityTypeConfiguration<PackageSelection>
{
    public void Configure(EntityTypeBuilder<PackageSelection> b)
    {
        b.ToTable("PackageSelections");
        b.HasKey(s => s.Id);
        b.HasIndex(s => new { s.AccountId, s.PlanLineId }).IsUnique();
        b.Property(s => s.Scope).HasConversion<int>();
        b.Property(s => s.RoomTypeIds).HasConversion(GuidList.Converter).Metadata.SetValueComparer(GuidList.Comparer);
        b.Property(s => s.AreaIds).HasConversion(GuidList.Converter).Metadata.SetValueComparer(GuidList.Comparer);
        b.Property(s => s.RoomTypeIds).HasMaxLength(PackageSelection.MaxListLength * 37);
        b.Property(s => s.AreaIds).HasMaxLength(PackageSelection.MaxListLength * 37);
    }

    private static class GuidList
    {
        public static readonly Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<List<Guid>, string> Converter = new(
            v => string.Join(',', v),
            v => string.IsNullOrEmpty(v) ? new List<Guid>() : v.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Guid.Parse).ToList());

        public static readonly ValueComparer<List<Guid>> Comparer = new(
            (a, b) => (a ?? new List<Guid>()).SequenceEqual(b ?? new List<Guid>()),
            v => v.Aggregate(0, (h, g) => HashCode.Combine(h, g)),
            v => v.ToList());
    }
}
