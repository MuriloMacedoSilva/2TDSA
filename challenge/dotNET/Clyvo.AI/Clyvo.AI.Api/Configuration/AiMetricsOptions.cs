namespace Clyvo.AI.Api.Configuration;

public sealed class AiMetricsOptions
{
    public const string SectionName = "AiMetrics";
    public bool Enabled { get; set; }
    public string? ConnectionString { get; set; }
}
