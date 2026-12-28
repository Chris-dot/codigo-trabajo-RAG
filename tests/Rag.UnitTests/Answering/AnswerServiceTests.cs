using Rag.Core.Answering;

namespace Rag.UnitTests.Answering;

public class AnswerServiceTests
{
    private static async Task<List<AnswerEvent>> Collect(IAsyncEnumerable<AnswerEvent> events)
    {
        var list = new List<AnswerEvent>();
        await foreach (var e in events)
        {
            list.Add(e);
        }

        return list;
    }

    [Fact]
    public async Task Streams_sources_then_tokens_then_citations_then_done()
    {
        var retriever = new FakeRetriever(
            FakeRetriever.Chunk("67", "Los trabajadores con más de un año de servicio tendrán derecho a un feriado anual de quince días hábiles."),
            FakeRetriever.Chunk("159", "El contrato de trabajo terminará en los siguientes casos."));
        var chat = new FakeChatProvider("groq", "Son quince días hábiles [1].");

        var events = await Collect(new AnswerService(retriever, chat).AnswerAsync("¿Cuántos días de vacaciones?"));

        var sources = Assert.IsType<SourcesEvent>(events[0]);
        Assert.Equal([1, 2], sources.Sources.Select(s => s.Number));
        Assert.Equal("Código del Trabajo, Art. 67 (Libro I)", sources.Sources[0].Heading);
        Assert.StartsWith("Los trabajadores", sources.Sources[0].Excerpt, StringComparison.Ordinal);

        Assert.Equal("Son quince días hábiles [1].", string.Concat(events.OfType<TokenEvent>().Select(t => t.Text)));

        var citations = Assert.IsType<CitationsEvent>(events[^2]);
        Assert.Equal("67", Assert.Single(citations.Citations).Articulo);

        var done = Assert.IsType<DoneEvent>(events[^1]);
        Assert.Equal("groq", done.Provider);
        Assert.Equal("answer.v1", done.PromptVersion);
        Assert.False(done.Refused);
    }

    [Fact]
    public async Task A_not_found_answer_is_marked_as_refused_and_cites_nothing()
    {
        var retriever = new FakeRetriever(FakeRetriever.Chunk("67", "Feriado anual."));
        var chat = new FakeChatProvider("gemini", "No encontré esto en el Código del Trabajo. [1]");

        var events = await Collect(new AnswerService(retriever, chat).AnswerAsync("¿Qué tiempo hará mañana?"));

        Assert.Empty(Assert.IsType<CitationsEvent>(events[^2]).Citations);
        Assert.True(Assert.IsType<DoneEvent>(events[^1]).Refused);
    }

    [Fact]
    public async Task The_model_gets_the_configured_number_of_chunks_with_their_headers()
    {
        var retriever = new FakeRetriever(
            FakeRetriever.Chunk("1", "uno"), FakeRetriever.Chunk("2", "dos"), FakeRetriever.Chunk("3", "tres"));
        var chat = new FakeChatProvider("groq", "Respuesta [2].");

        await Collect(new AnswerService(retriever, chat, new AnswerOptions { ContextChunks = 2 }).AnswerAsync("¿?"));

        Assert.Equal(2, retriever.LastTopK);
        var user = chat.LastMessages![1].Content;
        Assert.Contains("[2] Código del Trabajo, Art. 2 (Libro I)\ndos", user, StringComparison.Ordinal);
        Assert.DoesNotContain("tres", user, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Empty_questions_are_rejected(string question)
    {
        var service = new AnswerService(new FakeRetriever(), new FakeChatProvider("groq", "x"));

        await Assert.ThrowsAnyAsync<ArgumentException>(() => Collect(service.AnswerAsync(question)));
    }

    [Fact]
    public async Task Overlong_questions_are_rejected()
    {
        var service = new AnswerService(new FakeRetriever(), new FakeChatProvider("groq", "x"), new AnswerOptions { MaxQuestionLength = 10 });

        await Assert.ThrowsAsync<ArgumentException>(() => Collect(service.AnswerAsync(new string('a', 11))));
    }
}
