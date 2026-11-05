using Clyvo.AI.Api.Clients;
using Clyvo.AI.Api.Persistence;
using Clyvo.AI.Api.Services;
using Clyvo.AI.Api.Metrics;

namespace Clyvo.AI.Api.Tests;

public sealed class AiHistoryFlowTests
{
    [Fact]
    public async Task Enabled_SavesInternalSessionAndTerminalStatusWithoutClinicalText()
    {
        var history = new FakeHistory();
        var service = new AiService(new PromptBuilder(), new FakeClient(), history, new DisabledAiExecutionMetrics());
        var response = await service.ChatAsync(TestRequestFactory.CreateEmpty(), CancellationToken.None);
        Assert.Equal("Resposta fictícia", response.Answer);
        Assert.Equal("gemma3:1b", response.Model);
        Assert.Equal(AiService.Disclaimer, response.Disclaimer);
        Assert.Single(history.Sessions);
        Assert.Single(history.Interactions);
        Assert.Equal(history.Sessions[0], history.Interactions[0].SessionId);
        Assert.Equal(InteractionStatus.Completed, history.Interactions[0].Status);
    }

    [Fact]
    public async Task WriteFailure_BeforeGeneration_DoesNotCallProvider()
    {
        var client = new FakeClient();
        var history = new FakeHistory { FailCreate = true };
        await Assert.ThrowsAsync<IOException>(() => new AiService(new PromptBuilder(), client, history, new DisabledAiExecutionMetrics())
            .ChatAsync(TestRequestFactory.CreateEmpty(), CancellationToken.None));
        Assert.Equal(0, client.Calls);
    }

    [Fact]
    public async Task CompletionWriteFailure_DoesNotReturnSuccessfulAnswerOrMarkCompleted()
    {
        var history = new FakeHistory { FailCompletion = true };
        await Assert.ThrowsAsync<IOException>(() => new AiService(new PromptBuilder(), new FakeClient(), history, new DisabledAiExecutionMetrics())
            .ChatAsync(TestRequestFactory.CreateEmpty(), CancellationToken.None));
        Assert.Equal(InteractionStatus.Processing, Assert.Single(history.Interactions).Status);
    }

    [Fact]
    public async Task ProviderFailure_MarksInteractionFailed()
    {
        var history = new FakeHistory();
        await Assert.ThrowsAsync<InvalidOperationException>(() => new AiService(new PromptBuilder(), new FakeClient(true), history, new DisabledAiExecutionMetrics())
            .ChatAsync(TestRequestFactory.CreateEmpty(), CancellationToken.None));
        Assert.Equal(InteractionStatus.Failed, Assert.Single(history.Interactions).Status);
    }

    [Fact]
    public async Task Disabled_DoesNotNeedMongoAndKeepsResponseContract()
    {
        var response = await new AiService(new PromptBuilder(), new FakeClient(), new DisabledAiHistoryRepository(), new DisabledAiExecutionMetrics())
            .ChatAsync(TestRequestFactory.CreateEmpty(), CancellationToken.None);
        Assert.Equal(3, typeof(Clyvo.AI.Api.DTOs.AiResponse).GetProperties().Length);
        Assert.Equal("Resposta fictícia", response.Answer);
    }

    private sealed class FakeClient(bool fail = false) : IGemmaClient
    {
        public string ModelName => "gemma3:1b";
        public int Calls { get; private set; }
        public Task<string> GenerateAsync(string prompt, CancellationToken cancellationToken)
        {
            Calls++;
            return fail ? Task.FromException<string>(new InvalidOperationException("Provider failed")) : Task.FromResult("Resposta fictícia");
        }
    }

    private sealed class FakeHistory : IAiHistoryRepository
    {
        public bool Enabled => true;
        public bool FailCreate { get; init; }
        public bool FailCompletion { get; init; }
        public List<string> Sessions { get; } = [];
        public List<AiInteraction> Interactions { get; } = [];
        public Task CreateSessionAsync(string id, CancellationToken ct)
        {
            Sessions.Add(id);
            return Task.CompletedTask;
        }
        public Task<AiSession?> GetSessionAsync(string id, CancellationToken ct) => Task.FromResult<AiSession?>(null);
        public Task CreateInteractionAsync(string id, string sessionId, string model, CancellationToken ct)
        {
            if (FailCreate) throw new IOException("Write failed");
            Interactions.Add(new AiInteraction(id, sessionId, model, InteractionStatus.Processing, DateTime.UtcNow, DateTime.UtcNow));
            return Task.CompletedTask;
        }
        public Task SetStatusAsync(string id, InteractionStatus status, CancellationToken ct)
        {
            if (FailCompletion && status == InteractionStatus.Completed) throw new IOException("Update failed");
            var index = Interactions.FindIndex(x => x.Id == id);
            Interactions[index] = Interactions[index] with { Status = status };
            return Task.CompletedTask;
        }
        public Task<IReadOnlyList<AiInteraction>> ListInteractionsAsync(string sessionId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<AiInteraction>>(Interactions.Where(x => x.SessionId == sessionId).OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).ToList());
    }
}
