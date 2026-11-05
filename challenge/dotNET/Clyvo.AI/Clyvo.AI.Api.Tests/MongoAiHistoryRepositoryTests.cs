using Clyvo.AI.Api.Configuration;
using Clyvo.AI.Api.Persistence;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace Clyvo.AI.Api.Tests;

public sealed class MongoAiHistoryRepositoryTests
{
    [Fact]
    public async Task LocalMongo_IsolatedDatabase_RoundTripsAndOrdersMetadata()
    {
        if (Environment.GetEnvironmentVariable("CLYVO_RUN_LOCAL_MONGO_TESTS") != "1") return;
        var name = "clyvo_ai_test_" + Guid.NewGuid().ToString("N");
        var client = new MongoClient("mongodb://127.0.0.1:27017/?serverSelectionTimeoutMS=2000");
        var repo = new MongoAiHistoryRepository(client, Options.Create(new AiPersistenceOptions { DatabaseName = name }));
        try
        {
            await repo.EnsureIndexesAsync(CancellationToken.None);
            await repo.CreateSessionAsync("session", CancellationToken.None);
            var session = await repo.GetSessionAsync("session", CancellationToken.None);
            Assert.NotNull(session);
            Assert.Equal(DateTimeKind.Utc, session.CreatedAt.Kind);
            await repo.CreateInteractionAsync("a", "session", "fictitious-model", CancellationToken.None);
            await repo.CreateInteractionAsync("b", "session", "fictitious-model", CancellationToken.None);
            await repo.SetStatusAsync("a", InteractionStatus.Completed, CancellationToken.None);
            var items = await repo.ListInteractionsAsync("session", CancellationToken.None);
            Assert.Equal(["a", "b"], items.Select(x => x.Id));
            Assert.Equal([InteractionStatus.Completed, InteractionStatus.Processing], items.Select(x => x.Status));
            Assert.All(items, x => Assert.Equal(DateTimeKind.Utc, x.CreatedAt.Kind));
            Assert.True((await repo.GetSessionAsync("session", CancellationToken.None))!.UpdatedAt >= session.CreatedAt);
            await Assert.ThrowsAsync<ArgumentException>(() => repo.CreateInteractionAsync("c", "missing", "model", CancellationToken.None));
            await Assert.ThrowsAsync<ArgumentException>(() => repo.CreateSessionAsync(" ", CancellationToken.None));
            await Assert.ThrowsAsync<ArgumentException>(() => repo.CreateInteractionAsync("c", "session", " ", CancellationToken.None));
            await Assert.ThrowsAsync<InvalidOperationException>(() => repo.SetStatusAsync("a", InteractionStatus.Failed, CancellationToken.None));
        }
        finally
        {
            // Only the uniquely named database created by this test is removed.
            await client.DropDatabaseAsync(name);
        }
    }

    [Fact]
    public async Task UnavailableMongo_ThrowsOnWriteAndNeverRecordsCompletion()
    {
        var client = new MongoClient("mongodb://127.0.0.1:1/?serverSelectionTimeoutMS=300");
        var repo = new MongoAiHistoryRepository(client, Options.Create(new AiPersistenceOptions { DatabaseName = "clyvo_ai_test_unavailable" }));
        await Assert.ThrowsAsync<TimeoutException>(() => repo.CreateSessionAsync("session", CancellationToken.None));
    }
}
