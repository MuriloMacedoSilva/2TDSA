using Clyvo.AI.Api.Clients;
using Clyvo.AI.Api.Metrics;
using Clyvo.AI.Api.Persistence;
using Clyvo.AI.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Clyvo.AI.Api.Tests;

public sealed class AiMetricsTests
{
    [Fact]
    public async Task Migration_RoundTripsUtcMetadataAndRejectsSecondTransition()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AiMetricsDbContext>().UseSqlite(connection).Options;
        await using (var db = new AiMetricsDbContext(options))
        {
            await db.Database.MigrateAsync();
            var repo = new EfAiExecutionMetrics(db);
            var start = DateTime.UtcNow;
            await repo.StartAsync(new string('a', 32), "modelo-fictício", start, CancellationToken.None);
            var row = await db.Executions.AsNoTracking().SingleAsync();
            Assert.Equal(ExecutionState.Processing, row.State);
            Assert.Null(row.DurationMs);
            Assert.Equal(DateTimeKind.Utc, row.CreatedAtUtc.Kind);
            await repo.FinishAsync(row.Id, ExecutionState.Completed, 42, start.AddMilliseconds(42), CancellationToken.None);
            await Assert.ThrowsAsync<InvalidOperationException>(() => repo.FinishAsync(row.Id, ExecutionState.Failed, 43, DateTime.UtcNow, CancellationToken.None));
        }
        await using (var db = new AiMetricsDbContext(options))
        {
            var row = await db.Executions.SingleAsync();
            Assert.Equal("modelo-fictício", row.Model);
            Assert.Equal(ExecutionState.Completed, row.State);
            Assert.Equal(42, row.DurationMs);
            Assert.Equal(DateTimeKind.Utc, row.UpdatedAtUtc.Kind);
            Assert.Equal(6, typeof(AiExecution).GetProperties().Length);
        }
    }

    [Fact]
    public async Task InvalidInputs_AreRejectedBeforeWrite()
    {
        var options = new DbContextOptionsBuilder<AiMetricsDbContext>().UseSqlite("Data Source=:memory:").Options;
        await using var db = new AiMetricsDbContext(options);
        var repo = new EfAiExecutionMetrics(db);
        await Assert.ThrowsAsync<ArgumentException>(() => repo.StartAsync("", "model", DateTime.UtcNow, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => repo.StartAsync(new string('a', 32), " ", DateTime.UtcNow, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => repo.StartAsync(new string('a', 32), "model", DateTime.Now, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => repo.FinishAsync("id", ExecutionState.Processing, 1, DateTime.UtcNow, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => repo.FinishAsync("id", ExecutionState.Completed, -1, DateTime.UtcNow, CancellationToken.None));
    }

    [Fact]
    public async Task MissingDatabase_PreventsGeneration_AndDoesNotClaimCompleted()
    {
        var options = new DbContextOptionsBuilder<AiMetricsDbContext>().UseSqlite("Data Source=:memory:").Options;
        await using var db = new AiMetricsDbContext(options); // No migration: missing table.
        var client = new FakeClient();
        var service = new AiService(new PromptBuilder(), client, new DisabledAiHistoryRepository(), new EfAiExecutionMetrics(db));
        await Assert.ThrowsAsync<DbUpdateException>(() => service.ChatAsync(TestRequestFactory.CreateEmpty(), CancellationToken.None));
        Assert.Equal(0, client.Calls);
    }

    [Fact]
    public async Task ProviderFailure_MarksRelationalExecutionFailed()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AiMetricsDbContext>().UseSqlite(connection).Options;
        await using var db = new AiMetricsDbContext(options);
        await db.Database.MigrateAsync();
        var service = new AiService(new PromptBuilder(), new FakeClient(true), new DisabledAiHistoryRepository(), new EfAiExecutionMetrics(db));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ChatAsync(TestRequestFactory.CreateEmpty(), CancellationToken.None));
        var row = await db.Executions.AsNoTracking().SingleAsync();
        Assert.Equal(ExecutionState.Failed, row.State);
        Assert.NotNull(row.DurationMs);
    }

    [Fact]
    public async Task SuccessfulChat_PersistsCompletedExecutionWithoutClinicalContent()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AiMetricsDbContext>().UseSqlite(connection).Options;
        await using var db = new AiMetricsDbContext(options);
        await db.Database.MigrateAsync();
        var response = await new AiService(new PromptBuilder(), new FakeClient(), new DisabledAiHistoryRepository(), new EfAiExecutionMetrics(db))
            .ChatAsync(TestRequestFactory.CreateEmpty(), CancellationToken.None);
        Assert.Equal("Resposta fictícia", response.Answer);
        var row = await db.Executions.AsNoTracking().SingleAsync();
        Assert.Equal(ExecutionState.Completed, row.State);
        Assert.Equal("gemma3:1b", row.Model);
        Assert.NotNull(row.DurationMs);
        Assert.True(row.DurationMs >= 0);
        Assert.Equal(6, typeof(AiExecution).GetProperties().Length);
    }

    [Fact]
    public async Task DisabledMetrics_PreservesExistingResponse()
    {
        var response = await new AiService(new PromptBuilder(), new FakeClient(), new DisabledAiHistoryRepository(), new DisabledAiExecutionMetrics())
            .ChatAsync(TestRequestFactory.CreateEmpty(), CancellationToken.None);
        Assert.Equal("Resposta fictícia", response.Answer);
    }

    [Fact]
    public async Task FinalMetricWriteFailure_DoesNotReturnSuccess()
    {
        var metrics = new FailingMetrics();
        var client = new FakeClient();
        var service = new AiService(new PromptBuilder(), client, new DisabledAiHistoryRepository(), metrics);
        await Assert.ThrowsAsync<SqliteException>(() => service.ChatAsync(TestRequestFactory.CreateEmpty(), CancellationToken.None));
        Assert.Equal(1, client.Calls);
        Assert.Equal(ExecutionState.Processing, metrics.State);
    }

    private sealed class FailingMetrics : IAiExecutionMetrics
    {
        public bool Enabled => true;
        public ExecutionState State { get; private set; } = ExecutionState.Processing;
        public Task StartAsync(string id, string model, DateTime startedAtUtc, CancellationToken ct) => Task.CompletedTask;
        public Task FinishAsync(string id, ExecutionState state, long durationMs, DateTime finishedAtUtc, CancellationToken ct) =>
            Task.FromException(new SqliteException("Write failed", 5));
    }

    private sealed class FakeClient(bool fail = false) : IGemmaClient
    {
        public string ModelName => "gemma3:1b";
        public int Calls { get; private set; }
        public Task<string> GenerateAsync(string prompt, CancellationToken ct)
        {
            Calls++;
            return fail ? Task.FromException<string>(new InvalidOperationException("Provider failure")) : Task.FromResult("Resposta fictícia");
        }
    }
}
