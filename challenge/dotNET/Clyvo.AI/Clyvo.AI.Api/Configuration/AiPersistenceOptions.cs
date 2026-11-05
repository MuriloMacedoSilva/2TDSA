namespace Clyvo.AI.Api.Configuration;

public sealed class AiPersistenceOptions
{
    public const string SectionName = "AiPersistence";
    public bool Enabled { get; set; }
    public string? ConnectionString { get; set; }
    public string DatabaseName { get; set; } = "clyvo_ai";
}
