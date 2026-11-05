namespace Clyvo.AI.Api.Metrics;

// Operational metadata only. The ID may also identify the Mongo interaction.
public interface IAiExecutionMetrics
{
    bool Enabled { get; }
    Task StartAsync(string id, string model, DateTime startedAtUtc, CancellationToken cancellationToken);
    Task FinishAsync(string id, ExecutionState state, long durationMs, DateTime finishedAtUtc, CancellationToken cancellationToken);
}

public enum ExecutionState { Processing, Completed, Failed }
