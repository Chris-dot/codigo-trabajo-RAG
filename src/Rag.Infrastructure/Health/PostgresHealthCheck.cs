using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace Rag.Infrastructure.Health;

/// <summary>Checks that Postgres is reachable and the pgvector extension is installed.</summary>
public sealed class PostgresHealthCheck(NpgsqlDataSource dataSource) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var command = dataSource.CreateCommand(
                "SELECT extversion FROM pg_extension WHERE extname = 'vector'");
            var version = await command.ExecuteScalarAsync(cancellationToken) as string;

            return version is null
                ? HealthCheckResult.Unhealthy("Postgres is reachable but the pgvector extension is not installed.")
                : HealthCheckResult.Healthy(
                    "Postgres and pgvector are available.",
                    new Dictionary<string, object> { ["pgvector"] = version });
        }
        catch (Exception ex) when (ex is NpgsqlException or TimeoutException)
        {
            return HealthCheckResult.Unhealthy("Cannot reach Postgres.", ex);
        }
    }
}
