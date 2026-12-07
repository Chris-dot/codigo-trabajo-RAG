using Rag.Core.Abstractions;
using Rag.Core.Models;
using Rag.Infrastructure.Persistence;
using Rag.Infrastructure.Retrieval;

namespace Rag.IntegrationTests;

public class PostgresRetrieverTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    // Each topic has its own direction in embedding space, so vector search results are predictable.
    private static readonly Dictionary<string, int> Topics = new()
    {
        ["vacaciones"] = 0,
        ["despido"] = 1,
        ["sueldo"] = 2,
    };

    private readonly TopicEmbedder _embedder = new();

    public async Task InitializeAsync()
    {
        var store = new PostgresChunkStore(postgres.DataSource);
        var documentId = await store.GetOrCreateDocumentAsync("Código", "https://example.test/retriever");

        StoredChunk Chunk(int index, string articulo, string topic, string content) => new(
            index,
            content,
            $"hash-{index}",
            new ChunkMetadata(null, null, null, null, articulo, 1, "https://example.test/retriever"),
            TopicEmbedder.Vector(Topics[topic]));

        await store.UpsertChunksAsync(documentId,
        [
            Chunk(0, "67", "vacaciones", "Los trabajadores tendrán derecho a un feriado anual de quince días hábiles."),
            Chunk(1, "161", "despido", "El empleador podrá poner término al contrato invocando las necesidades de la empresa."),
            Chunk(2, "44", "sueldo", "El monto mensual del sueldo no podrá ser inferior al ingreso mínimo mensual."),
            Chunk(3, "177", "despido", "El finiquito deberá constar por escrito y ser ratificado ante el inspector del trabajo."),
        ]);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Vector_search_ranks_by_meaning()
    {
        var retriever = new PostgresRetriever(postgres.DataSource, _embedder);

        var results = await retriever.RetrieveAsync("me van a echar del trabajo [despido]", 2, RetrievalMode.Vector);

        Assert.All(results, r => Assert.Contains(r.Chunk.Metadata.Articulo, new[] { "161", "177" }));
        Assert.True(results[0].Score > 0.99);
    }

    [Fact]
    public async Task Keyword_search_matches_stemmed_spanish_words_without_requiring_all_of_them()
    {
        var retriever = new PostgresRetriever(postgres.DataSource, _embedder);

        // "finiquitos" and "escritos" stem to the chunk's "finiquito" / "escrito"; "bicicleta" matches nothing.
        var results = await retriever.RetrieveAsync("¿Los finiquitos deben ser escritos o en bicicleta?", 3, RetrievalMode.Keyword);

        Assert.Equal("177", results[0].Chunk.Metadata.Articulo);
    }

    [Fact]
    public async Task Keyword_search_with_only_stop_words_returns_nothing()
    {
        var retriever = new PostgresRetriever(postgres.DataSource, _embedder);

        var results = await retriever.RetrieveAsync("¿de la que el?", 3, RetrievalMode.Keyword);

        Assert.Empty(results);
    }

    [Fact]
    public async Task Hybrid_search_combines_both_lists()
    {
        var retriever = new PostgresRetriever(postgres.DataSource, _embedder);

        // The embedding points to "vacaciones" (Art. 67) while the words point to the finiquito (Art. 177).
        var results = await retriever.RetrieveAsync("finiquito escrito ratificado [vacaciones]", 2, RetrievalMode.Hybrid);
        var articles = results.Select(r => r.Chunk.Metadata.Articulo).ToList();

        Assert.Contains("67", articles);
        Assert.Contains("177", articles);
        Assert.Equal("https://example.test/retriever", results[0].Chunk.Metadata.SourceUrl);
    }

    [Fact]
    public async Task A_question_naming_an_article_gets_that_article_first()
    {
        var retriever = new PostgresRetriever(postgres.DataSource, _embedder);

        // Vector and keyword signals both point elsewhere; the explicit reference wins.
        var results = await retriever.RetrieveAsync("¿Qué dice el artículo 44 sobre el finiquito? [vacaciones]", 3, RetrievalMode.Hybrid);

        Assert.Equal("44", results[0].Chunk.Metadata.Articulo);
        Assert.Equal(3, results.Count);
    }

    [Fact]
    public async Task Article_lookup_can_be_turned_off()
    {
        var retriever = new PostgresRetriever(postgres.DataSource, _embedder, new RetrievalOptions { UseArticleLookup = false });

        var results = await retriever.RetrieveAsync("¿Qué dice el artículo 44? [vacaciones]", 1, RetrievalMode.Vector);

        Assert.Equal("67", results[0].Chunk.Metadata.Articulo);
    }

    /// <summary>
    /// Embeds a question by the topic written in brackets at its end, e.g. "... [despido]".
    /// Keyword-only tests never call it, so their questions have no brackets.
    /// </summary>
    private sealed class TopicEmbedder : IEmbedder
    {
        public int Dimensions => 384;

        public static float[] Vector(int topic)
        {
            var vector = new float[384];
            vector[topic] = 1;
            return vector;
        }

        public Task<float[]> EmbedQueryAsync(string query, CancellationToken cancellationToken = default)
        {
            var topic = query[(query.LastIndexOf('[') + 1)..query.LastIndexOf(']')];
            return Task.FromResult(Vector(Topics[topic]));
        }

        public Task<IReadOnlyList<float[]>> EmbedPassagesAsync(IReadOnlyList<string> passages, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
