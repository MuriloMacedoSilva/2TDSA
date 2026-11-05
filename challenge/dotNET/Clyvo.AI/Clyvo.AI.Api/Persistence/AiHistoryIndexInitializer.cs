namespace Clyvo.AI.Api.Persistence;

public sealed class AiHistoryIndexInitializer(MongoAiHistoryRepository repository) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => repository.EnsureIndexesAsync(cancellationToken);
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
