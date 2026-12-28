using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Rag.Core.Abstractions;
using Rag.Infrastructure.Embeddings;
using Rag.Infrastructure.Health;
using Rag.Infrastructure.Llm;
using Rag.Infrastructure.Persistence;
using Rag.Infrastructure.Retrieval;

namespace Rag.Infrastructure;

public static class DependencyInjection
{
    public const string PostgresConnectionStringName = "Postgres";

    /// <param name="contentRoot">Relative paths in configuration (the model folder) are resolved against it.</param>
    public static IServiceCollection AddRagInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        string? contentRoot = null)
    {
        // Resolved lazily, so the app can start (and /health can answer) before the database is configured.
        services.AddSingleton(_ =>
        {
            var connectionString = configuration.GetConnectionString(PostgresConnectionStringName)
                ?? throw new InvalidOperationException(
                    $"Connection string '{PostgresConnectionStringName}' is not configured. " +
                    "Set it in appsettings.Development.json, user-secrets, or the " +
                    $"ConnectionStrings__{PostgresConnectionStringName} environment variable.");

            return RagDataSource.Create(connectionString);
        });

        services.AddSingleton<IChunkStore, PostgresChunkStore>();
        services.AddSingleton<DatabaseMigrator>();

        // The ONNX model loads on first use (about 0.5 GB), so only resolve it where embeddings are needed.
        var modelDirectory = configuration[$"{E5EmbedderOptions.SectionName}:ModelDirectory"]
            ?? new E5EmbedderOptions().ModelDirectory;
        if (contentRoot is not null && !Path.IsPathRooted(modelDirectory))
        {
            modelDirectory = Path.GetFullPath(Path.Combine(contentRoot, modelDirectory));
        }

        services.AddSingleton(new E5EmbedderOptions { ModelDirectory = modelDirectory });
        services.AddSingleton<IEmbedder>(sp => new E5OnnxEmbedder(sp.GetRequiredService<E5EmbedderOptions>()));

        services.AddSingleton(new RetrievalOptions());
        services.AddSingleton<IRetriever, PostgresRetriever>();

        services.AddRagLlm(configuration);

        services.AddHealthChecks()
            .AddCheck<PostgresHealthCheck>("postgres", tags: [HealthTags.Ready])
            .AddCheck<LlmHealthCheck>("llm", tags: [HealthTags.Ready]);

        return services;
    }
}
