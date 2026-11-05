namespace Clyvo.AI.Api.Metrics;

public sealed class DisabledAiExecutionMetrics : IAiExecutionMetrics
{
    public bool Enabled => false;
    public Task StartAsync(string id, string model, DateTime startedAtUtc, CancellationToken cancellationToken) => Task.CompletedTask;
    public Task FinishAsync(string id, ExecutionState state, long durationMs, DateTime finishedAtUtc, CancellationToken cancellationToken) => Task.CompletedTask;
}
