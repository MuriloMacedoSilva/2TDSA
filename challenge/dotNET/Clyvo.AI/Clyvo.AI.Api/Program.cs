using Clyvo.AI.Api.Clients;
using Clyvo.AI.Api.Configuration;
using Clyvo.AI.Api.Exceptions;
using Clyvo.AI.Api.Services;
using Clyvo.AI.Api.Persistence;
using Microsoft.AspNetCore.Diagnostics;
using MongoDB.Driver;
using Clyvo.AI.Api.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();

builder.Services
    .AddOptions<AiOptions>()
    .Bind(builder.Configuration.GetSection(AiOptions.SectionName))
    .ValidateDataAnnotations()
    .Validate(
        options => string.Equals(options.Provider, "Ollama", StringComparison.OrdinalIgnoreCase),
        "AI:Provider must be Ollama in this version.")
    .Validate(
        options => Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var uri) &&
                   (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps),
        "AI:BaseUrl must be an absolute HTTP or HTTPS URL.")
    .ValidateOnStart();

builder.Services.AddOptions<AiPersistenceOptions>()
    .Bind(builder.Configuration.GetSection(AiPersistenceOptions.SectionName))
    .Validate(o => !o.Enabled || (Uri.TryCreate(o.ConnectionString, UriKind.Absolute, out var uri) &&
        (uri.Scheme == "mongodb" || uri.Scheme == "mongodb+srv") &&
        !string.IsNullOrWhiteSpace(o.DatabaseName) && !string.Equals(o.DatabaseName, "clyvo_exports", StringComparison.OrdinalIgnoreCase)),
        "AI persistence requires a MongoDB connection string and a dedicated database (never clyvo_exports).")
    .ValidateOnStart();

if (builder.Configuration.GetValue<bool>("AiPersistence:Enabled"))
{
    builder.Services.AddSingleton<IMongoClient>(sp => new MongoClient(sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<AiPersistenceOptions>>().Value.ConnectionString));
    builder.Services.AddSingleton<MongoAiHistoryRepository>();
    builder.Services.AddSingleton<IAiHistoryRepository>(sp => sp.GetRequiredService<MongoAiHistoryRepository>());
    builder.Services.AddHostedService<AiHistoryIndexInitializer>();
}
else
{
    builder.Services.AddSingleton<IAiHistoryRepository, DisabledAiHistoryRepository>();
}

builder.Services.AddOptions<AiMetricsOptions>()
    .Bind(builder.Configuration.GetSection(AiMetricsOptions.SectionName))
    .Validate(o => !o.Enabled || (!string.IsNullOrWhiteSpace(o.ConnectionString) &&
        o.ConnectionString.Contains("Data Source=", StringComparison.OrdinalIgnoreCase)),
        "AI metrics require an explicit SQLite connection string (Data Source=...).")
    .ValidateOnStart();

if (builder.Configuration.GetValue<bool>("AiMetrics:Enabled"))
{
    builder.Services.AddDbContext<AiMetricsDbContext>((sp, options) =>
        options.UseSqlite(sp.GetRequiredService<IOptions<AiMetricsOptions>>().Value.ConnectionString));
    builder.Services.AddScoped<IAiExecutionMetrics, EfAiExecutionMetrics>();
}
else
{
    builder.Services.AddSingleton<IAiExecutionMetrics, DisabledAiExecutionMetrics>();
}

builder.Services.AddSingleton<PromptBuilder>();
builder.Services.AddScoped<AiService>();
builder.Services.AddHttpClient<IGemmaClient, OllamaGemmaClient>((serviceProvider, client) =>
{
    var options = serviceProvider
        .GetRequiredService<Microsoft.Extensions.Options.IOptions<AiOptions>>()
        .Value;
    client.BaseAddress = new Uri(options.BaseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseExceptionHandler(exceptionApp => exceptionApp.Run(async context =>
{
    var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    var logger = context.RequestServices
        .GetRequiredService<ILoggerFactory>()
        .CreateLogger("GlobalExceptionHandler");

    var (status, title) = exception switch
    {
        AiProviderException { Kind: AiProviderFailureKind.Unavailable } =>
            (StatusCodes.Status503ServiceUnavailable, "Provedor de IA indisponível"),
        AiProviderException { Kind: AiProviderFailureKind.Timeout } =>
            (StatusCodes.Status504GatewayTimeout, "Tempo limite do provedor de IA excedido"),
        AiProviderException =>
            (StatusCodes.Status502BadGateway, "Resposta inválida do provedor de IA"),
        MongoException or TimeoutException =>
            (StatusCodes.Status503ServiceUnavailable, "Histórico de IA indisponível"),
        Microsoft.EntityFrameworkCore.DbUpdateException or Microsoft.Data.Sqlite.SqliteException =>
            (StatusCodes.Status503ServiceUnavailable, "Métricas de IA indisponíveis"),
        _ => (StatusCodes.Status500InternalServerError, "Erro interno inesperado")
    };

    if (exception is MongoException or TimeoutException or Microsoft.EntityFrameworkCore.DbUpdateException or Microsoft.Data.Sqlite.SqliteException)
    {
        logger.LogWarning("AI persistence unavailable");
    }
    else if (status == StatusCodes.Status500InternalServerError)
    {
        logger.LogError(exception, "Unexpected error while processing the request");
    }
    else
    {
        logger.LogWarning(exception, "AI provider request failed with mapped status {StatusCode}", status);
    }

    context.Response.StatusCode = status;
    await Results.Problem(statusCode: status, title: title).ExecuteAsync(context);
}));

app.MapControllers();
app.MapHealthChecks("/health");

app.Run();

public partial class Program;
