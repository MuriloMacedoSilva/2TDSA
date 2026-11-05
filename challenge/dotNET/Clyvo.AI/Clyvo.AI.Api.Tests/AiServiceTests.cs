using Clyvo.AI.Api.Clients;
using Clyvo.AI.Api.Services;
using Clyvo.AI.Api.Persistence;
using Clyvo.AI.Api.Metrics;

namespace Clyvo.AI.Api.Tests;

public sealed class AiServiceTests
{
    [Fact]
    public async Task ChatAsync_CallsClientAndBuildsResponseWithModel()
    {
        var client = new FakeGemmaClient("gemma3:1b", "Resumo seguro.");
        var service = new AiService(new PromptBuilder(), client, new DisabledAiHistoryRepository(), new DisabledAiExecutionMetrics());

        var response = await service.ChatAsync(TestRequestFactory.CreateEmpty(), CancellationToken.None);

        Assert.Equal(1, client.CallCount);
        Assert.Contains("Luna", client.LastPrompt);
        Assert.Equal("Resumo seguro.", response.Answer);
        Assert.Equal("gemma3:1b", response.Model);
        Assert.Equal(AiService.Disclaimer, response.Disclaimer);
    }

    private sealed class FakeGemmaClient(string modelName, string answer) : IGemmaClient
    {
        public string ModelName { get; } = modelName;
        public int CallCount { get; private set; }
        public string LastPrompt { get; private set; } = string.Empty;

        public Task<string> GenerateAsync(string prompt, CancellationToken cancellationToken)
        {
            CallCount++;
            LastPrompt = prompt;
            return Task.FromResult(answer);
        }
    }
}
