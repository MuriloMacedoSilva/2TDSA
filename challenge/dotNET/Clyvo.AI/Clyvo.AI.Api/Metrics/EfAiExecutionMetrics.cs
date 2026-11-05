using Microsoft.EntityFrameworkCore;

namespace Clyvo.AI.Api.Metrics;

public sealed class EfAiExecutionMetrics(AiMetricsDbContext db) : IAiExecutionMetrics
{
    public bool Enabled => true;

    public async Task StartAsync(string id, string model, DateTime startedAtUtc, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Length != 32) throw new ArgumentException("Invalid execution ID", nameof(id));
        if (string.IsNullOrWhiteSpace(model) || model.Length > 100) throw new ArgumentException("Invalid model", nameof(model));
        if (startedAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required", nameof(startedAtUtc));
        db.Executions.Add(new AiExecution
        {
            Id = id, Model = model, State = ExecutionState.Processing,
            CreatedAtUtc = startedAtUtc, UpdatedAtUtc = startedAtUtc
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task FinishAsync(string id, ExecutionState state, long durationMs, DateTime finishedAtUtc, CancellationToken cancellationToken)
    {
        if (state is not (ExecutionState.Completed or ExecutionState.Failed)) throw new ArgumentException("Terminal state required", nameof(state));
        if (durationMs < 0) throw new ArgumentOutOfRangeException(nameof(durationMs));
        if (finishedAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required", nameof(finishedAtUtc));

        // Conditional update prevents a second/late transition from overwriting the first one.
        var rows = await db.Executions.Where(x => x.Id == id && x.State == ExecutionState.Processing)
            .ExecuteUpdateAsync(updates => updates
                .SetProperty(x => x.State, state)
                .SetProperty(x => x.DurationMs, durationMs)
                .SetProperty(x => x.UpdatedAtUtc, finishedAtUtc), cancellationToken);
        if (rows != 1) throw new InvalidOperationException("Execution not found or already finalized");
    }
}
