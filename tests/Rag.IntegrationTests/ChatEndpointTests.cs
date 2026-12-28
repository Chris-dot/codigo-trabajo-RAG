using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Rag.Core.Abstractions;
using Rag.Core.Models;

namespace Rag.IntegrationTests;

/// <summary>POST /api/chat end to end through ASP.NET Core, with retrieval and the LLM replaced by fakes.</summary>
public class ChatEndpointTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private HttpClient Client(IChatProvider chat) => factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
    {
        services.AddSingleton<IRetriever>(new StaticRetriever());
        services.AddSingleton(chat);
    })).CreateClient();

    [Fact]
    public async Task Streams_sources_tokens_citations_and_done_as_server_sent_events()
    {
        using var client = Client(new ScriptedChat("Son quince días hábiles [1]."));

        using var response = await client.PostAsJsonAsync("/api/chat", new { question = "¿Cuántos días de vacaciones me corresponden?" });
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);

        var events = body.Split("\n\n", StringSplitOptions.RemoveEmptyEntries)
            .Select(e => e.Split('\n')[0].Replace("event: ", "", StringComparison.Ordinal))
            .ToList();
        Assert.Equal("sources", events[0]);
        Assert.Contains("token", events);
        Assert.Equal(["citations", "done"], events.TakeLast(2));
        Assert.Contains("\"articulo\":\"67\"", body, StringComparison.Ordinal);
        Assert.Contains("\"provider\":\"scripted\"", body, StringComparison.Ordinal);
        Assert.Contains("Código del Trabajo", body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task An_empty_question_is_a_validation_error(string question)
    {
        using var client = Client(new ScriptedChat("x"));

        using var response = await client.PostAsJsonAsync("/api/chat", new { question });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("question", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_overlong_question_is_a_validation_error()
    {
        using var client = Client(new ScriptedChat("x"));

        using var response = await client.PostAsJsonAsync("/api/chat", new { question = new string('a', 1001) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task When_no_provider_can_answer_the_stream_ends_with_an_error_event()
    {
        using var client = Client(new ScriptedChat(fail: true));

        using var response = await client.PostAsJsonAsync("/api/chat", new { question = "¿Vacaciones?" });
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("event: error", body, StringComparison.Ordinal);
        Assert.Contains("llm_unavailable", body, StringComparison.Ordinal);
        Assert.DoesNotContain("event: done", body, StringComparison.Ordinal);
    }

    private sealed class StaticRetriever : IRetriever
    {
        public Task<IReadOnlyList<RetrievedChunk>> RetrieveAsync(string query, int topK, CancellationToken cancellationToken = default) =>
            RetrieveAsync(query, topK, RetrievalMode.Hybrid, cancellationToken);

        public Task<IReadOnlyList<RetrievedChunk>> RetrieveAsync(string query, int topK, RetrievalMode mode, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<RetrievedChunk>>(
            [
                new(new DocumentChunk(
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    "Código del Trabajo, Art. 67 (Libro I, Título I, Capítulo VII)\nLos trabajadores con más de un año de servicio tendrán derecho a un feriado anual de quince días hábiles.",
                    new ChunkMetadata("LIBRO I", "TITULO I", "CAPITULO VII", null, "67", 47, "https://www.bcn.cl/leychile/navegar?idNorma=207436")), 0.9),
            ]);
    }

    private sealed class ScriptedChat(string answer = "", bool fail = false) : IChatProvider
    {
        public string Name => "scripted";

        public async IAsyncEnumerable<ChatDelta> StreamAsync(IReadOnlyList<ChatMessage> messages, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            if (fail)
            {
                throw new ChatUnavailableException("All LLM providers failed.", [new TimeoutException()]);
            }

            foreach (var word in answer.Split(' '))
            {
                yield return new ChatDelta("scripted", word + " ");
            }
        }
    }
}
