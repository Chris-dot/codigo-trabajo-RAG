using System.Net;
using System.Text;
using System.Text.Json;
using Rag.Core.Abstractions;
using Rag.Core.Models;
using Rag.Infrastructure.Llm;

namespace Rag.UnitTests.Llm;

public class OpenAiCompatibleChatProviderTests
{
    private static readonly LlmProviderOptions Groq = new()
    {
        Name = "Groq",
        BaseUrl = "https://api.groq.com/openai/v1/",
        Model = "llama-3.3-70b-versatile",
        ApiKey = "test-key",
    };

    private static readonly ChatMessage[] Messages =
    [
        new(ChatRole.System, "reglas"),
        new(ChatRole.User, "¿Cuántos días de vacaciones?"),
    ];

    private static string Sse(params string[] contents) =>
        string.Concat(contents.Select(c => $"data: {{\"choices\":[{{\"delta\":{{\"content\":{JsonSerializer.Serialize(c)}}}}}]}}\n\n"))
        + ": keep-alive comment\n\n"
        + "data: {\"choices\":[{\"delta\":{},\"finish_reason\":\"stop\"}]}\n\n"
        + "data: [DONE]\n\n";

    private static async Task<List<ChatDelta>> Read(IChatProvider provider)
    {
        var deltas = new List<ChatDelta>();
        await foreach (var delta in provider.StreamAsync(Messages))
        {
            deltas.Add(delta);
        }

        return deltas;
    }

    [Fact]
    public async Task Streams_the_content_deltas_until_done()
    {
        var handler = new StubHandler(HttpStatusCode.OK, Sse("Son ", "quince ", "días [1]."));

        var deltas = await Read(new OpenAiCompatibleChatProvider(new StubFactory(handler), Groq));

        Assert.Equal("Son quince días [1].", string.Concat(deltas.Select(d => d.Text)));
        Assert.All(deltas, d => Assert.Equal("groq", d.Provider));
    }

    [Fact]
    public async Task Sends_an_openai_style_streaming_request()
    {
        var handler = new StubHandler(HttpStatusCode.OK, Sse("ok"));

        await Read(new OpenAiCompatibleChatProvider(new StubFactory(handler), Groq));

        var request = handler.Requests.Single();
        Assert.Equal("https://api.groq.com/openai/v1/chat/completions", request.Uri);
        Assert.Equal("Bearer test-key", request.Authorization);

        using var body = JsonDocument.Parse(request.Body);
        var root = body.RootElement;
        Assert.Equal("llama-3.3-70b-versatile", root.GetProperty("model").GetString());
        Assert.True(root.GetProperty("stream").GetBoolean());
        Assert.Equal(1024, root.GetProperty("max_tokens").GetInt32());
        Assert.Equal(["system", "user"], root.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("role").GetString()));
        Assert.False(root.TryGetProperty("reasoning_effort", out _));
    }

    [Fact]
    public async Task Reasoning_effort_is_sent_only_when_configured()
    {
        var handler = new StubHandler(HttpStatusCode.OK, Sse("ok"));
        var gemini = Groq with { Name = "Gemini", BaseUrl = "https://generativelanguage.googleapis.com/v1beta/openai/", Model = "gemini-flash-latest", ReasoningEffort = "low" };

        await Read(new OpenAiCompatibleChatProvider(new StubFactory(handler), gemini));

        var request = handler.Requests.Single();
        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/openai/chat/completions", request.Uri);
        using var body = JsonDocument.Parse(request.Body);
        Assert.Equal("low", body.RootElement.GetProperty("reasoning_effort").GetString());
    }

    [Fact]
    public async Task An_error_status_becomes_a_provider_exception_with_the_detail()
    {
        var handler = new StubHandler(HttpStatusCode.TooManyRequests, "{\"error\":{\"message\":\"Rate limit reached\"}}");

        var error = await Assert.ThrowsAsync<ChatProviderException>(() => Read(new OpenAiCompatibleChatProvider(new StubFactory(handler), Groq)));

        Assert.Equal(HttpStatusCode.TooManyRequests, error.StatusCode);
        Assert.True(error.IsTransient);
        Assert.Contains("Rate limit reached", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_error_object_inside_the_stream_is_raised()
    {
        Assert.Throws<InvalidOperationException>(() => OpenAiCompatibleChatProvider.ParseDelta("{\"error\":{\"message\":\"overloaded\"}}"));
    }

    [Theory]
    [InlineData("{\"choices\":[]}")]
    [InlineData("{\"choices\":[{\"delta\":{\"role\":\"assistant\"}}]}")]
    [InlineData("{\"choices\":[{\"delta\":{\"content\":null}}]}")]
    public void Chunks_without_text_yield_nothing(string json)
    {
        Assert.Null(OpenAiCompatibleChatProvider.ParseDelta(json));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("key", true)]
    public void A_provider_counts_as_configured_only_with_a_key(string? key, bool configured)
    {
        Assert.Equal(configured, (Groq with { ApiKey = key }).IsConfigured);
    }

    private sealed class StubFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public List<(string Uri, string? Authorization, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((
                request.RequestUri!.ToString(),
                request.Headers.Authorization?.ToString(),
                await request.Content!.ReadAsStringAsync(cancellationToken)));

            return new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, status == HttpStatusCode.OK ? "text/event-stream" : "application/json"),
            };
        }
    }
}
