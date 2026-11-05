using System.Net;
using System.Text;
using Clyvo.AI.Api.Clients;
using Clyvo.AI.Api.Configuration;
using Clyvo.AI.Api.Exceptions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Clyvo.AI.Api.Tests;

public sealed class OllamaGemmaClientTests
{
    [Fact]
    public async Task GenerateAsync_WithValidResponse_ReturnsContentAndSendsExpectedContract()
    {
        var handler = new StubHttpMessageHandler(async (request, _) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("http://localhost:11434/api/chat", request.RequestUri?.ToString());
            var body = await request.Content!.ReadAsStringAsync();
            Assert.Contains("\"model\":\"gemma3:1b\"", body);
            Assert.Contains("\"stream\":false", body);
            Assert.Contains("\"role\":\"system\"", body);
            Assert.Contains("\"role\":\"user\"", body);
            Assert.Contains("prompt seguro", body);
            return JsonResponse("""{"model":"gemma3:1b","message":{"role":"assistant","content":"  Resposta da Gemma.  "},"done":true}""");
        });
        var client = CreateClient(handler);

        var answer = await client.GenerateAsync("prompt seguro", CancellationToken.None);

        Assert.Equal("Resposta da Gemma.", answer);
        Assert.Equal("gemma3:1b", client.ModelName);
    }

    [Fact]
    public async Task GenerateAsync_WhenHttpClientTimesOut_ThrowsTimeoutFailure()
    {
        var handler = new StubHttpMessageHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
            return JsonResponse("{}");
        });
        var client = CreateClient(handler, TimeSpan.FromMilliseconds(20));

        var exception = await Assert.ThrowsAsync<AiProviderException>(
            () => client.GenerateAsync("prompt", CancellationToken.None));

        Assert.Equal(AiProviderFailureKind.Timeout, exception.Kind);
    }

    [Fact]
    public async Task GenerateAsync_WhenOllamaReturns500_ThrowsProviderError()
    {
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.InternalServerError)));
        var client = CreateClient(handler);

        var exception = await Assert.ThrowsAsync<AiProviderException>(
            () => client.GenerateAsync("prompt", CancellationToken.None));

        Assert.Equal(AiProviderFailureKind.ProviderError, exception.Kind);
    }

    [Fact]
    public async Task GenerateAsync_WithInvalidJson_ThrowsInvalidResponse()
    {
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(JsonResponse("not-json")));
        var client = CreateClient(handler);

        var exception = await Assert.ThrowsAsync<AiProviderException>(
            () => client.GenerateAsync("prompt", CancellationToken.None));

        Assert.Equal(AiProviderFailureKind.InvalidResponse, exception.Kind);
    }

    [Fact]
    public async Task GenerateAsync_WhenConnectionFails_ThrowsUnavailableFailure()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            throw new HttpRequestException("Connection refused"));
        var client = CreateClient(handler);

        var exception = await Assert.ThrowsAsync<AiProviderException>(
            () => client.GenerateAsync("prompt", CancellationToken.None));

        Assert.Equal(AiProviderFailureKind.Unavailable, exception.Kind);
    }

    private static OllamaGemmaClient CreateClient(
        HttpMessageHandler handler,
        TimeSpan? timeout = null)
    {
        var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://localhost:11434/"),
            Timeout = timeout ?? TimeSpan.FromSeconds(120)
        };
        var options = Options.Create(new AiOptions
        {
            Provider = "Ollama",
            Model = "gemma3:1b",
            BaseUrl = "http://localhost:11434",
            TimeoutSeconds = 120
        });
        return new OllamaGemmaClient(
            httpClient,
            options,
            NullLogger<OllamaGemmaClient>.Instance);
    }

    private static HttpResponseMessage JsonResponse(string content) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(content, Encoding.UTF8, "application/json")
    };

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responseFactory)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => responseFactory(request, cancellationToken);
    }
}
