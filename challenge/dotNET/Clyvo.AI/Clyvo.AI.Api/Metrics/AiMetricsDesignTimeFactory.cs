using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Clyvo.AI.Api.Metrics;

// Only used by dotnet ef to generate migrations. No institutional database connection is required.
public sealed class AiMetricsDesignTimeFactory : IDesignTimeDbContextFactory<AiMetricsDbContext>
{
    public AiMetricsDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("AiMetrics__ConnectionString") ?? "Data Source=:memory:";
        var options = new DbContextOptionsBuilder<AiMetricsDbContext>()
            .UseSqlite(connection).Options;
        return new AiMetricsDbContext(options);
    }
}
