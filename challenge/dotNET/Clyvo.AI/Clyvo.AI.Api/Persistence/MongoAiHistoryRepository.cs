using Clyvo.AI.Api.Configuration;
using Microsoft.Extensions.Options;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace Clyvo.AI.Api.Persistence;

public sealed class MongoAiHistoryRepository : IAiHistoryRepository
{
    private readonly IMongoCollection<SessionDocument> _sessions;
    private readonly IMongoCollection<InteractionDocument> _interactions;

    public bool Enabled => true;

    public MongoAiHistoryRepository(IMongoClient client, IOptions<AiPersistenceOptions> options)
    {
        var database = client.GetDatabase(options.Value.DatabaseName);
        _sessions = database.GetCollection<SessionDocument>("ai_sessions");
        _interactions = database.GetCollection<InteractionDocument>("ai_interactions");
    }

    public async Task EnsureIndexesAsync(CancellationToken cancellationToken)
    {
        await _interactions.Indexes.CreateOneAsync(
            new CreateIndexModel<InteractionDocument>(
                Builders<InteractionDocument>.IndexKeys.Ascending(x => x.SessionId).Ascending(x => x.CreatedAt).Ascending(x => x.Id),
                new CreateIndexOptions { Name = "session_chronological" }), cancellationToken: cancellationToken);
    }

    public async Task CreateSessionAsync(string id, CancellationToken cancellationToken)
    {
        RequireId(id);
        var now = DateTime.UtcNow;
        await _sessions.InsertOneAsync(new SessionDocument { Id = id, CreatedAt = now, UpdatedAt = now }, cancellationToken: cancellationToken);
    }

    public async Task<AiSession?> GetSessionAsync(string id, CancellationToken cancellationToken)
    {
        RequireId(id);
        var doc = await _sessions.Find(x => x.Id == id).FirstOrDefaultAsync(cancellationToken);
        return doc is null ? null : new AiSession(doc.Id, doc.CreatedAt, doc.UpdatedAt);
    }

    public async Task CreateInteractionAsync(string id, string sessionId, string model, CancellationToken cancellationToken)
    {
        RequireId(id);
        RequireId(sessionId);
        if (string.IsNullOrWhiteSpace(model)) throw new ArgumentException("Model is required", nameof(model));
        if (await GetSessionAsync(sessionId, cancellationToken) is null) throw new ArgumentException("Session does not exist", nameof(sessionId));
        var now = DateTime.UtcNow;
        await _interactions.InsertOneAsync(new InteractionDocument
        {
            Id = id, SessionId = sessionId, Model = model, Status = InteractionStatus.Processing.ToString(),
            CreatedAt = now, UpdatedAt = now
        }, cancellationToken: cancellationToken);
        await _sessions.UpdateOneAsync(x => x.Id == sessionId, Builders<SessionDocument>.Update.Set(x => x.UpdatedAt, now), cancellationToken: cancellationToken);
    }

    public async Task SetStatusAsync(string id, InteractionStatus status, CancellationToken cancellationToken)
    {
        RequireId(id);
        if (status == InteractionStatus.Processing || !Enum.IsDefined(status)) throw new ArgumentException("Invalid terminal status", nameof(status));
        var now = DateTime.UtcNow;
        var result = await _interactions.UpdateOneAsync(
            x => x.Id == id && x.Status == nameof(InteractionStatus.Processing),
            Builders<InteractionDocument>.Update.Set(x => x.Status, status.ToString()).Set(x => x.UpdatedAt, now),
            cancellationToken: cancellationToken);
        if (result.ModifiedCount != 1) throw new InvalidOperationException("Interaction not found or already finalized");
    }

    public async Task<IReadOnlyList<AiInteraction>> ListInteractionsAsync(string sessionId, CancellationToken cancellationToken)
    {
        RequireId(sessionId);
        var docs = await _interactions.Find(x => x.SessionId == sessionId)
            .SortBy(x => x.CreatedAt).ThenBy(x => x.Id).ToListAsync(cancellationToken);
        return docs.Select(x => new AiInteraction(x.Id, x.SessionId, x.Model, Enum.Parse<InteractionStatus>(x.Status), x.CreatedAt, x.UpdatedAt)).ToList();
    }

    private static void RequireId(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("ID is required", nameof(id));
    }

    public sealed class SessionDocument
    {
        [BsonId] public string Id { get; set; } = string.Empty;
        [BsonElement("createdAt")] public DateTime CreatedAt { get; set; }
        [BsonElement("updatedAt")] public DateTime UpdatedAt { get; set; }
    }

    public sealed class InteractionDocument
    {
        [BsonId] public string Id { get; set; } = string.Empty;
        [BsonElement("sessionId")] public string SessionId { get; set; } = string.Empty;
        [BsonElement("model")] public string Model { get; set; } = string.Empty;
        [BsonElement("status")] public string Status { get; set; } = string.Empty;
        [BsonElement("createdAt")] public DateTime CreatedAt { get; set; }
        [BsonElement("updatedAt")] public DateTime UpdatedAt { get; set; }
    }
}
