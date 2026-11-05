using System.ComponentModel.DataAnnotations;

namespace Clyvo.AI.Api.Configuration;

public sealed class AiOptions
{
    public const string SectionName = "AI";

    [Required]
    public string Provider { get; init; } = "Ollama";

    [Required]
    public string Model { get; init; } = "gemma3:1b";

    [Required]
    public string BaseUrl { get; init; } = "http://localhost:11434";

    [Range(1, 600)]
    public int TimeoutSeconds { get; init; } = 120;
}
