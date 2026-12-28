namespace Rag.Infrastructure.Llm;

/// <summary>
/// One LLM provider reached through an OpenAI-compatible chat completions API.
/// Bound from configuration section <c>Llm:&lt;Name&gt;</c>; the API key comes from user-secrets or
/// environment variables (<c>Llm__Groq__ApiKey</c>), never from appsettings.json.
/// </summary>
public sealed record LlmProviderOptions
{
    public string Name { get; init; } = string.Empty;

    /// <summary>Base URL ending in a slash, e.g. https://api.groq.com/openai/v1/.</summary>
    public string BaseUrl { get; init; } = string.Empty;

    public string Model { get; init; } = string.Empty;

    public string? ApiKey { get; init; }

    /// <summary>
    /// Use another provider's key, e.g. a second Gemini model with the Gemini key, so the secret is stored once.
    /// </summary>
    public string? ApiKeyFrom { get; init; }

    public double Temperature { get; init; } = 0.2;

    public int MaxTokens { get; init; } = 1024;

    /// <summary>Optional OpenAI-style <c>reasoning_effort</c> (Gemini thinking models). Left out when null.</summary>
    public string? ReasoningEffort { get; init; }

    /// <summary>Time to wait for the response headers.</summary>
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(20);

    /// <summary>Longest silence allowed between streamed chunks.</summary>
    public TimeSpan IdleTimeout { get; init; } = TimeSpan.FromSeconds(30);

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey)
        && Uri.TryCreate(BaseUrl, UriKind.Absolute, out _)
        && !string.IsNullOrWhiteSpace(Model);
}

public sealed record LlmOptions
{
    public const string SectionName = "Llm";

    /// <summary>Providers to try, in order. Unconfigured ones (no API key) are skipped.</summary>
    public IReadOnlyList<string> Order { get; init; } = ["Groq", "Gemini", "GeminiLite"];
}
