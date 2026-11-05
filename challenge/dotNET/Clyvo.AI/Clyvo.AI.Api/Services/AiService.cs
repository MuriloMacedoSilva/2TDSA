using Clyvo.AI.Api.Clients;
using Clyvo.AI.Api.DTOs;
using Clyvo.AI.Api.Persistence;
using Clyvo.AI.Api.Metrics;
using System.Diagnostics;

namespace Clyvo.AI.Api.Services;

public sealed class AiService(PromptBuilder promptBuilder, IGemmaClient gemmaClient, IAiHistoryRepository history, IAiExecutionMetrics metrics)
{
    public const string Disclaimer =
        "Esta resposta é informativa e não substitui avaliação, diagnóstico ou orientação de um médico-veterinário.";

    public async Task<AiResponse> ChatAsync(AiRequest request, CancellationToken cancellationToken)
    {
        var prompt = promptBuilder.Build(request);
        var executionId = Guid.NewGuid().ToString("N");
        // No trusted caller identity/session is supplied by Java. One opaque, internal session per call.
        string? interactionId = null;
        if (history.Enabled)
        {
            var sessionId = Guid.NewGuid().ToString("N");
            interactionId = executionId;
            await history.CreateSessionAsync(sessionId, cancellationToken);
            await history.CreateInteractionAsync(interactionId, sessionId, gemmaClient.ModelName, cancellationToken);
        }

        if (metrics.Enabled)
            await metrics.StartAsync(executionId, gemmaClient.ModelName, DateTime.UtcNow, cancellationToken);

        string answer;
        var stopwatch = Stopwatch.StartNew();
        try
        {
            answer = await gemmaClient.GenerateAsync(prompt, cancellationToken);
        }
        catch
        {
            stopwatch.Stop();
            if (interactionId is not null)
            {
                try { await history.SetStatusAsync(interactionId, InteractionStatus.Failed, CancellationToken.None); }
                catch { /* Keep the original provider failure; PENDING never implies completion. */ }
            }
            if (metrics.Enabled)
            {
                try { await metrics.FinishAsync(executionId, ExecutionState.Failed, stopwatch.ElapsedMilliseconds, DateTime.UtcNow, CancellationToken.None); }
                catch { /* Preserve the provider error; Processing is not Completed. */ }
            }
            throw;
        }
        stopwatch.Stop();
        if (interactionId is not null)
            await history.SetStatusAsync(interactionId, InteractionStatus.Completed, cancellationToken);
        if (metrics.Enabled)
            await metrics.FinishAsync(executionId, ExecutionState.Completed, stopwatch.ElapsedMilliseconds, DateTime.UtcNow, cancellationToken);
        return new AiResponse(answer, Disclaimer, gemmaClient.ModelName);
    }
}
