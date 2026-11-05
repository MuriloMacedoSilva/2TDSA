using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Clyvo.AI.Api.Configuration;
using Clyvo.AI.Api.Exceptions;
using Microsoft.Extensions.Options;

namespace Clyvo.AI.Api.Clients;

public sealed class OllamaGemmaClient(
    HttpClient httpClient,
    IOptions<AiOptions> options,
    ILogger<OllamaGemmaClient> logger) : IGemmaClient
{
    private readonly AiOptions _options = options.Value;

    public string ModelName => _options.Model;

    public async Task<string> GenerateAsync(string prompt, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        logger.LogInformation("Starting Ollama generation with model {Model}", ModelName);

        try
        {
            var request = new OllamaChatRequest(
                ModelName,
                false,
                [
                    new OllamaMessage("system", prompt),
                    new OllamaMessage(
                        "user",
                        "Responda à pergunta delimitada no contexto seguindo todas as regras prioritárias.")
                ]);

            using var response = await httpClient.PostAsJsonAsync("api/chat", request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "Ollama returned status {StatusCode} for model {Model}",
                    (int)response.StatusCode,
                    ModelName);
                throw new AiProviderException(
                    AiProviderFailureKind.ProviderError,
                    $"Ollama returned HTTP {(int)response.StatusCode}.");
            }

            OllamaChatResponse? payload;
            try
            {
                payload = await response.Content.ReadFromJsonAsync<OllamaChatResponse>(
                    cancellationToken: cancellationToken);
            }
            catch (JsonException exception)
            {
                throw new AiProviderException(
                    AiProviderFailureKind.InvalidResponse,
                    "Ollama returned malformed JSON.",
                    exception);
            }

            if (payload?.Done != true || string.IsNullOrWhiteSpace(payload.Message?.Content))
            {
                throw new AiProviderException(
                    AiProviderFailureKind.InvalidResponse,
                    "Ollama returned an empty response.");
            }

            return payload.Message.Content.Trim();
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Ollama timed out for model {Model}", ModelName);
            throw new AiProviderException(
                AiProviderFailureKind.Timeout,
                "Ollama request timed out.",
                exception);
        }
        catch (HttpRequestException exception) when (exception.StatusCode is null)
        {
            logger.LogWarning(exception, "Ollama is unavailable at {BaseUrl}", _options.BaseUrl);
            throw new AiProviderException(
                AiProviderFailureKind.Unavailable,
                "Ollama is unavailable.",
                exception);
        }
        finally
        {
            stopwatch.Stop();
            logger.LogInformation(
                "Ollama generation with model {Model} finished in {ElapsedMilliseconds} ms",
                ModelName,
                stopwatch.ElapsedMilliseconds);
        }
    }

    private sealed record OllamaChatRequest(
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("stream")] bool Stream,
        [property: JsonPropertyName("messages")] IReadOnlyList<OllamaMessage> Messages);

    private sealed record OllamaMessage(
        [property: JsonPropertyName("role")] string Role,
        [property: JsonPropertyName("content")] string Content);

    private sealed record OllamaChatResponse(
        [property: JsonPropertyName("message")] OllamaMessage? Message,
        [property: JsonPropertyName("done")] bool Done);
}
