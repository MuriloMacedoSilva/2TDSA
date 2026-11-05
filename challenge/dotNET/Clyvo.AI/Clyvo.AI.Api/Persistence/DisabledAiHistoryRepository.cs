namespace Clyvo.AI.Api.Persistence;

public sealed class DisabledAiHistoryRepository : IAiHistoryRepository
{
    public bool Enabled => false;
    public Task CreateSessionAsync(string id, CancellationToken cancellationToken) => Task.CompletedTask;
    public Task<AiSession?> GetSessionAsync(string id, CancellationToken cancellationToken) => Task.FromResult<AiSession?>(null);
    public Task CreateInteractionAsync(string id, string sessionId, string model, CancellationToken cancellationToken) => Task.CompletedTask;
    public Task SetStatusAsync(string id, InteractionStatus status, CancellationToken cancellationToken) => Task.CompletedTask;
    public Task<IReadOnlyList<AiInteraction>> ListInteractionsAsync(string sessionId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<AiInteraction>>([]);
}
