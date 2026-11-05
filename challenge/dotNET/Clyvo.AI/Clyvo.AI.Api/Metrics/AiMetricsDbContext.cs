using Microsoft.EntityFrameworkCore;

namespace Clyvo.AI.Api.Metrics;

public sealed class AiMetricsDbContext(DbContextOptions<AiMetricsDbContext> options) : DbContext(options)
{
    public DbSet<AiExecution> Executions => Set<AiExecution>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        var entity = builder.Entity<AiExecution>();
        entity.ToTable("ai_executions");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).HasColumnName("id").HasMaxLength(32).ValueGeneratedNever();
        entity.Property(x => x.Model).HasColumnName("model").HasMaxLength(100).IsRequired();
        entity.Property(x => x.State).HasColumnName("state").HasConversion<string>().HasMaxLength(20).IsRequired();
        entity.Property(x => x.DurationMs).HasColumnName("duration_ms");
        entity.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc")
            .HasConversion(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc)).IsRequired();
        entity.Property(x => x.UpdatedAtUtc).HasColumnName("updated_at_utc")
            .HasConversion(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc)).IsRequired();
        entity.HasIndex(x => new { x.State, x.CreatedAtUtc });
    }
}
