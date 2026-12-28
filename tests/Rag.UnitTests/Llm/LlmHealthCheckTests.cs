using Microsoft.Extensions.Diagnostics.HealthChecks;
using Rag.Infrastructure.Health;
using Rag.Infrastructure.Llm;

namespace Rag.UnitTests.Llm;

public class LlmHealthCheckTests
{
    private static LlmProviderOptions Provider(string name, string? key) =>
        new() { Name = name, BaseUrl = "https://example.test/v1/", Model = "m", ApiKey = key };

    [Theory]
    [InlineData("k", "k", HealthStatus.Healthy)]
    [InlineData("k", null, HealthStatus.Degraded)]
    [InlineData(null, null, HealthStatus.Unhealthy)]
    public async Task Status_depends_on_how_many_providers_have_a_key(string? groqKey, string? geminiKey, HealthStatus expected)
    {
        var status = new LlmProviderStatus([Provider("Groq", groqKey), Provider("Gemini", geminiKey)]);

        var result = await new LlmHealthCheck(status).CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(expected, result.Status);
        Assert.Equal(["groq", "gemini"], status.Configured.Concat(status.Missing).Order().Reverse());
    }
}
