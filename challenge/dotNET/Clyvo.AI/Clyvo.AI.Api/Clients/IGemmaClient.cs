namespace Clyvo.AI.Api.Clients;

public interface IGemmaClient
{
    string ModelName { get; }

    Task<string> GenerateAsync(string prompt, CancellationToken cancellationToken);
}
