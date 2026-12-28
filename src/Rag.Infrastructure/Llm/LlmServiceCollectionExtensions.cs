using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Polly;
using Polly.Timeout;
using Rag.Core.Abstractions;

namespace Rag.Infrastructure.Llm;

public static class LlmServiceCollectionExtensions
{
    /// <summary>
    /// Registers one resilient HttpClient per provider and an <see cref="IChatProvider"/> that falls back
    /// through them in <c>Llm:Order</c>. Providers without an API key are skipped.
    /// </summary>
    public static IServiceCollection AddRagLlm(this IServiceCollection services, IConfiguration configuration)
    {
        var order = configuration.GetSection($"{LlmOptions.SectionName}:Order").Get<string[]>() is { Length: > 0 } configured
            ? configured
            : [.. new LlmOptions().Order];

        var providers = order
            .Select(name => (configuration.GetSection($"{LlmOptions.SectionName}:{name}").Get<LlmProviderOptions>() ?? new LlmProviderOptions())
                with { Name = name })
            .ToList();

        // A provider can borrow another's key (two Gemini models, one Gemini key).
        providers = providers
            .Select(p => string.IsNullOrWhiteSpace(p.ApiKey) && p.ApiKeyFrom is { Length: > 0 } source
                ? p with { ApiKey = configuration[$"{LlmOptions.SectionName}:{source}:ApiKey"] }
                : p)
            .ToList();

        foreach (var provider in providers)
        {
            services.AddHttpClient(OpenAiCompatibleChatProvider.HttpClientName(provider.Name), client =>
                {
                    // Resilience handles timeouts; streams are bounded by the provider's idle timeout instead.
                    client.Timeout = Timeout.InfiniteTimeSpan;
                })
                .AddResilienceHandler("llm", pipeline => ConfigureResilience(pipeline, provider));
        }

        services.AddSingleton(new LlmProviderStatus(providers));
        services.AddSingleton<IChatProvider>(sp =>
        {
            var factory = sp.GetRequiredService<IHttpClientFactory>();
            var configuredProviders = providers
                .Where(p => p.IsConfigured)
                .Select(p => (IChatProvider)new OpenAiCompatibleChatProvider(factory, p))
                .ToList();
            return new FallbackChatProvider(configuredProviders, sp.GetRequiredService<ILogger<FallbackChatProvider>>());
        });

        return services;
    }

    private static void ConfigureResilience(ResiliencePipelineBuilder<HttpResponseMessage> pipeline, LlmProviderOptions provider)
    {
        // Outermost to innermost: one quick retry for blips, a breaker that stops hammering a failing
        // provider, and a timeout per attempt. 429 is not retried: the fallback moves to the next provider.
        pipeline.AddRetry(new HttpRetryStrategyOptions
        {
            MaxRetryAttempts = 1,
            Delay = TimeSpan.FromMilliseconds(500),
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = true,
            ShouldHandle = args => ValueTask.FromResult(args.Outcome switch
            {
                { Exception: HttpRequestException or TimeoutRejectedException } => true,
                { Result: { } response } => (int)response.StatusCode >= 500 || response.StatusCode == HttpStatusCode.RequestTimeout,
                _ => false,
            }),
        });

        pipeline.AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
        {
            FailureRatio = 0.5,
            MinimumThroughput = 4,
            SamplingDuration = TimeSpan.FromMinutes(1),
            BreakDuration = TimeSpan.FromSeconds(30),
        });

        pipeline.AddTimeout(provider.RequestTimeout);
    }
}

/// <summary>Which providers are configured, for the readiness check. Never exposes keys.</summary>
public sealed class LlmProviderStatus(IReadOnlyList<LlmProviderOptions> providers)
{
    public IReadOnlyList<string> Configured { get; } = providers.Where(p => p.IsConfigured).Select(p => p.Name.ToLowerInvariant()).ToList();

    public IReadOnlyList<string> Missing { get; } = providers.Where(p => !p.IsConfigured).Select(p => p.Name.ToLowerInvariant()).ToList();
}
