namespace Clyvo.AI.Api.Persistence;

public enum InteractionStatus { Processing, Completed, Failed }

public sealed record AiSession(string Id, DateTime CreatedAt, DateTime UpdatedAt);
public sealed record AiInteraction(string Id, string SessionId, string Model, InteractionStatus Status, DateTime CreatedAt, DateTime UpdatedAt);

// Internal persistence contract: never includes the clinical prompt, question or generated answer.
public interface IAiHistoryRepository
{
    bool Enabled { get; }
    Task CreateSessionAsync(string id, CancellationToken cancellationToken);
    Task<AiSession?> GetSessionAsync(string id, CancellationToken cancellationToken);
    Task CreateInteractionAsync(string id, string sessionId, string model, CancellationToken cancellationToken);
    Task SetStatusAsync(string id, InteractionStatus status, CancellationToken cancellationToken);
    Task<IReadOnlyList<AiInteraction>> ListInteractionsAsync(string sessionId, CancellationToken cancellationToken);
}
