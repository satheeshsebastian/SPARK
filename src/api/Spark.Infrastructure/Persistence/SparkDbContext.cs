using Microsoft.EntityFrameworkCore;

namespace Spark.Infrastructure.Persistence;

/// <summary>
/// The single EF Core context. Entity mappings are discovered by assembly scan for every
/// <see cref="IEntityTypeConfiguration{TEntity}"/> in Infrastructure, so later stories only add configuration files.
/// </summary>
public class SparkDbContext(DbContextOptions<SparkDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SparkDbContext).Assembly);
    }
}
