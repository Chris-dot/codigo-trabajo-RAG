using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Rag.Core.Abstractions;
using Rag.Infrastructure.Llm;

namespace Rag.UnitTests.Llm;

public class LlmConfigurationTests
{
    private static ServiceProvider Build(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new ServiceCollection().AddLogging().AddRagLlm(configuration).BuildServiceProvider();
    }

    private static readonly Dictionary<string, string?> Base = new()
    {
        ["Llm:Order:0"] = "Groq",
        ["Llm:Order:1"] = "Gemini",
        ["Llm:Order:2"] = "GeminiLite",
        ["Llm:Groq:BaseUrl"] = "https://api.groq.com/openai/v1/",
        ["Llm:Groq:Model"] = "m1",
        ["Llm:Gemini:BaseUrl"] = "https://generativelanguage.googleapis.com/v1beta/openai/",
        ["Llm:Gemini:Model"] = "m2",
        ["Llm:GeminiLite:BaseUrl"] = "https://generativelanguage.googleapis.com/v1beta/openai/",
        ["Llm:GeminiLite:Model"] = "m3",
        ["Llm:GeminiLite:ApiKeyFrom"] = "Gemini",
    };

    [Fact]
    public void Providers_follow_the_configured_order_and_share_keys_when_asked()
    {
        var settings = new Dictionary<string, string?>(Base) { ["Llm:Groq:ApiKey"] = "g", ["Llm:Gemini:ApiKey"] = "k" };
        using var services = Build(settings);

        var fallback = Assert.IsType<FallbackChatProvider>(services.GetRequiredService<IChatProvider>());

        Assert.Equal("groq>gemini>geminilite", fallback.Name);
        Assert.Equal(["groq", "gemini", "geminilite"], services.GetRequiredService<LlmProviderStatus>().Configured);
    }

    [Fact]
    public void Providers_without_a_key_are_skipped()
    {
        var settings = new Dictionary<string, string?>(Base) { ["Llm:Gemini:ApiKey"] = "k" };
        using var services = Build(settings);

        var status = services.GetRequiredService<LlmProviderStatus>();

        Assert.Equal(["gemini", "geminilite"], status.Configured);
        Assert.Equal(["groq"], status.Missing);
        Assert.Equal("gemini>geminilite", services.GetRequiredService<IChatProvider>().Name);
    }
}
