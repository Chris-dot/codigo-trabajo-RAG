using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Rag.Core.Abstractions;
using Rag.Core.Models;
using Rag.Infrastructure.Llm;
using Rag.UnitTests.Answering;

namespace Rag.UnitTests.Llm;

public class FallbackChatProviderTests
{
    private static readonly ChatMessage[] Messages = [new(ChatRole.User, "¿?")];

    private static FallbackChatProvider Fallback(params IChatProvider[] providers) =>
        new(providers, NullLogger<FallbackChatProvider>.Instance);

    private static async Task<(string Text, string Provider)> Read(IChatProvider provider)
    {
        var text = string.Empty;
        var name = string.Empty;
        await foreach (var delta in provider.StreamAsync(Messages))
        {
            text += delta.Text;
            name = delta.Provider;
        }

        return (text, name);
    }

    [Fact]
    public void Name_lists_the_providers_in_order()
    {
        Assert.Equal("groq>gemini", Fallback(new FakeChatProvider("groq", "a"), new FakeChatProvider("gemini", "b")).Name);
    }

    [Fact]
    public async Task The_first_provider_answers_when_it_works()
    {
        var gemini = new FakeChatProvider("gemini", "respaldo");

        var (text, provider) = await Read(Fallback(new FakeChatProvider("groq", "hola mundo"), gemini));

        Assert.Equal("hola mundo", text);
        Assert.Equal("groq", provider);
        Assert.Equal(0, gemini.Calls);
    }

    [Fact]
    public async Task A_rate_limited_provider_is_skipped()
    {
        var groq = new FakeChatProvider("groq", failBeforeStart: new ChatProviderException("groq", HttpStatusCode.TooManyRequests, "rate limit"));

        var (text, provider) = await Read(Fallback(groq, new FakeChatProvider("gemini", "respuesta de respaldo")));

        Assert.Equal("respuesta de respaldo", text);
        Assert.Equal("gemini", provider);
    }

    [Fact]
    public async Task An_empty_answer_moves_on_to_the_next_provider()
    {
        var (text, provider) = await Read(Fallback(new FakeChatProvider("groq", ""), new FakeChatProvider("gemini", "algo")));

        Assert.Equal("algo", text);
        Assert.Equal("gemini", provider);
    }

    [Fact]
    public async Task A_failure_after_the_answer_started_is_not_hidden_by_switching_providers()
    {
        var groq = new FakeChatProvider("groq", "uno dos", failAfterFirst: new HttpRequestException("connection reset"));
        var gemini = new FakeChatProvider("gemini", "otra");

        await Assert.ThrowsAsync<HttpRequestException>(() => Read(Fallback(groq, gemini)));
        Assert.Equal(0, gemini.Calls);
    }

    [Fact]
    public async Task When_every_provider_fails_all_failures_are_reported()
    {
        var error = await Assert.ThrowsAsync<ChatUnavailableException>(() => Read(Fallback(
            new FakeChatProvider("groq", failBeforeStart: new TimeoutException("slow")),
            new FakeChatProvider("gemini", failBeforeStart: new ChatProviderException("gemini", HttpStatusCode.Unauthorized, "bad key")))));

        Assert.Equal(2, error.Failures.Count);
        Assert.Contains("slow", error.Message, StringComparison.Ordinal);
        Assert.Contains("401", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_configured_provider_is_reported_clearly()
    {
        var error = await Assert.ThrowsAsync<ChatUnavailableException>(() => Read(Fallback()));

        Assert.Contains("Llm:Groq:ApiKey", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Caller_cancellation_is_not_treated_as_a_provider_failure()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var gemini = new FakeChatProvider("gemini", "x");
        var groq = new FakeChatProvider("groq", failBeforeStart: new OperationCanceledException(cancellation.Token));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in Fallback(groq, gemini).StreamAsync(Messages, cancellation.Token))
            {
            }
        });
        Assert.Equal(0, gemini.Calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, true)]
    [InlineData(HttpStatusCode.RequestTimeout, true)]
    [InlineData(HttpStatusCode.Unauthorized, false)]
    [InlineData(HttpStatusCode.NotFound, false)]
    public void Transient_errors_are_told_apart_from_configuration_errors(HttpStatusCode status, bool transient)
    {
        Assert.Equal(transient, new ChatProviderException("groq", status, "").IsTransient);
    }
}
