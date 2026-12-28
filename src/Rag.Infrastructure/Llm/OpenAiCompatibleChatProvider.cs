using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Rag.Core.Abstractions;
using Rag.Core.Models;

namespace Rag.Infrastructure.Llm;

/// <summary>
/// Streams chat completions from any OpenAI-compatible endpoint (Groq, Gemini) — see ADR 0005.
/// The HttpClient comes from IHttpClientFactory with retry, circuit breaker and timeout attached.
/// </summary>
public sealed class OpenAiCompatibleChatProvider(IHttpClientFactory httpClientFactory, LlmProviderOptions options)
    : IChatProvider
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public string Name => options.Name.ToLowerInvariant();

    /// <summary>The named HttpClient for a provider (resilience is configured per name).</summary>
    public static string HttpClientName(string provider) => $"llm-{provider.ToLowerInvariant()}";

    public async IAsyncEnumerable<ChatDelta> StreamAsync(
        IReadOnlyList<ChatMessage> messages,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(messages);

        var body = new CompletionRequest(
            options.Model,
            messages.Select(m => new RequestMessage(m.Role.ToString().ToLowerInvariant(), m.Content)).ToList(),
            Stream: true,
            options.Temperature,
            options.MaxTokens,
            options.ReasoningEffort);

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(options.BaseUrl), "chat/completions"))
        {
            Content = new StringContent(JsonSerializer.Serialize(body, Json), Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        var client = httpClientFactory.CreateClient(HttpClientName(options.Name));
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var detail = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new ChatProviderException(Name, response.StatusCode, detail.Length > 300 ? detail[..300] : detail);
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream, Encoding.UTF8);

        // A stream that goes silent must not hold the request forever.
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        while (true)
        {
            idle.CancelAfter(options.IdleTimeout);
            string? line;
            try
            {
                line = await reader.ReadLineAsync(idle.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException($"{Name} sent nothing for {options.IdleTimeout.TotalSeconds:0} s.");
            }

            if (line is null)
            {
                yield break;
            }

            // Server-sent events: "data: {json}" lines; blank lines separate events; ":" lines are comments.
            if (!line.StartsWith("data:", StringComparison.Ordinal))
            {
                continue;
            }

            var data = line["data:".Length..].Trim();
            if (data == "[DONE]")
            {
                yield break;
            }

            if (ParseDelta(data) is { Length: > 0 } text)
            {
                yield return new ChatDelta(Name, text);
            }
        }
    }

    internal static string? ParseDelta(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        if (root.TryGetProperty("error", out var error))
        {
            throw new InvalidOperationException($"Provider error in stream: {error}");
        }

        if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
        {
            return null;
        }

        return choices[0].TryGetProperty("delta", out var delta)
            && delta.TryGetProperty("content", out var content)
            && content.ValueKind == JsonValueKind.String
                ? content.GetString()
                : null;
    }

    private sealed record CompletionRequest(
        string Model,
        IReadOnlyList<RequestMessage> Messages,
        bool Stream,
        double Temperature,
        [property: JsonPropertyName("max_tokens")] int MaxTokens,
        [property: JsonPropertyName("reasoning_effort")] string? ReasoningEffort);

    private sealed record RequestMessage(string Role, string Content);
}
