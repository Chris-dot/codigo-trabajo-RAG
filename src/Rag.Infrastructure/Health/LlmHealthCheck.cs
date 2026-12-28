using Microsoft.Extensions.Diagnostics.HealthChecks;
using Rag.Infrastructure.Llm;

namespace Rag.Infrastructure.Health;

/// <summary>
/// Reports which LLM providers are configured. It does not call them: a readiness probe must not
/// spend free-tier quota. Degraded with one provider (no fallback), unhealthy with none.
/// </summary>
public sealed class LlmHealthCheck(LlmProviderStatus status) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var data = new Dictionary<string, object>
        {
            ["configured"] = status.Configured,
            ["missing"] = status.Missing,
        };

        return Task.FromResult(status.Configured.Count switch
        {
            0 => HealthCheckResult.Unhealthy("No LLM provider has an API key.", data: data),
            1 => HealthCheckResult.Degraded($"Only {status.Configured[0]} is configured; there is no fallback.", data: data),
            _ => HealthCheckResult.Healthy($"Providers in order: {string.Join(" → ", status.Configured)}.", data),
        });
    }
}
