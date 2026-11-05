namespace Clyvo.AI.Api.Metrics;

public sealed class AiExecution
{
    public string Id { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public ExecutionState State { get; set; }
    public long? DurationMs { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}
