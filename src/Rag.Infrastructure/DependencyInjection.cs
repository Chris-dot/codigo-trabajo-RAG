using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Rag.Infrastructure.Health;

namespace Rag.Infrastructure;

public static class DependencyInjection
{
    public const string PostgresConnectionStringName = "Postgres";

    public static IServiceCollection AddRagInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Resolved lazily, so the app can start (and /health can answer) before the database is configured.
        services.AddSingleton(_ =>
        {
            var connectionString = configuration.GetConnectionString(PostgresConnectionStringName)
                ?? throw new InvalidOperationException(
                    $"Connection string '{PostgresConnectionStringName}' is not configured. " +
                    "Set it in appsettings.Development.json, user-secrets, or the " +
                    $"ConnectionStrings__{PostgresConnectionStringName} environment variable.");

            return NpgsqlDataSource.Create(connectionString);
        });

        services.AddHealthChecks()
            .AddCheck<PostgresHealthCheck>("postgres", tags: [HealthTags.Ready]);

        return services;
    }
}
