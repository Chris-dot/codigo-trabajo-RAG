using Rag.Core.Abstractions;
using Rag.Core.Models;
using Rag.Ingestion;
using Rag.Ingestion.Chunking;
using Rag.Ingestion.Parsing;

namespace Rag.UnitTests.Ingestion;

public class IngestionServiceTests
{
    private static IReadOnlyList<ChunkDraft> Chunks(params string[] texts) =>
        ArticleChunker.Chunk(texts.Select((t, i) => new ParsedArticle((i + 1).ToString(), t, StructurePath.Root, 1)));

    [Fact]
    public async Task First_run_embeds_and_stores_every_chunk()
    {
        var store = new InMemoryChunkStore();
        var embedder = new CountingEmbedder();
        var service = new IngestionService(embedder, store);

        var result = await service.IngestAsync("Código", "https://example.test", Chunks("Uno.", "Dos.", "Tres."));

        Assert.Equal(3, result.Embedded);
        Assert.Equal(0, result.Unchanged);
        Assert.Equal(3, store.Chunks.Count);
        Assert.Equal(3, embedder.PassagesEmbedded);
        Assert.Equal(DocumentStatus.Ready, store.Status);
    }

    [Fact]
    public async Task Second_run_on_the_same_document_embeds_nothing()
    {
        var store = new InMemoryChunkStore();
        var embedder = new CountingEmbedder();
        var service = new IngestionService(embedder, store);
        var chunks = Chunks("Uno.", "Dos.", "Tres.");

        await service.IngestAsync("Código", "https://example.test", chunks);
        var second = await service.IngestAsync("Código", "https://example.test", chunks);

        Assert.Equal(0, second.Embedded);
        Assert.Equal(3, second.Unchanged);
        Assert.Equal(3, embedder.PassagesEmbedded);
        Assert.Equal(1, store.DocumentsCreated);
    }

    [Fact]
    public async Task Only_changed_chunks_are_re_embedded_and_stale_ones_are_deleted()
    {
        var store = new InMemoryChunkStore();
        var embedder = new CountingEmbedder();
        var service = new IngestionService(embedder, store);

        await service.IngestAsync("Código", "https://example.test", Chunks("Uno.", "Dos.", "Tres."));
        var result = await service.IngestAsync("Código", "https://example.test", Chunks("Uno.", "Dos modificado."));

        Assert.Equal(1, result.Embedded);
        Assert.Equal(1, result.Unchanged);
        Assert.Equal(1, result.Deleted);
        Assert.Equal([0, 1], store.Chunks.Keys.Order());
        Assert.Contains("Dos modificado.", store.Chunks[1].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Failure_marks_the_document_as_failed()
    {
        var store = new InMemoryChunkStore();
        var service = new IngestionService(new FailingEmbedder(), store);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.IngestAsync("Código", "https://example.test", Chunks("Uno.")));

        Assert.Equal(DocumentStatus.Failed, store.Status);
        Assert.Equal("model exploded", store.Error);
    }

    [Fact]
    public async Task Embeddings_are_requested_in_batches()
    {
        var embedder = new CountingEmbedder();
        var service = new IngestionService(embedder, new InMemoryChunkStore());

        await service.IngestAsync("Código", "https://example.test", Chunks("A.", "B.", "C.", "D.", "E."), batchSize: 2);

        Assert.Equal([2, 2, 1], embedder.BatchSizes);
    }

    private sealed class CountingEmbedder : IEmbedder
    {
        public int PassagesEmbedded { get; private set; }

        public List<int> BatchSizes { get; } = [];

        public int Dimensions => 3;

        public Task<float[]> EmbedQueryAsync(string query, CancellationToken cancellationToken = default) =>
            Task.FromResult(new float[] { 1, 0, 0 });

        public Task<IReadOnlyList<float[]>> EmbedPassagesAsync(IReadOnlyList<string> passages, CancellationToken cancellationToken = default)
        {
            PassagesEmbedded += passages.Count;
            BatchSizes.Add(passages.Count);
            return Task.FromResult<IReadOnlyList<float[]>>(passages.Select(_ => new float[] { 0, 1, 0 }).ToList());
        }
    }

    private sealed class FailingEmbedder : IEmbedder
    {
        public int Dimensions => 3;

        public Task<float[]> EmbedQueryAsync(string query, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("model exploded");

        public Task<IReadOnlyList<float[]>> EmbedPassagesAsync(IReadOnlyList<string> passages, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("model exploded");
    }

    private sealed class InMemoryChunkStore : IChunkStore
    {
        private readonly Dictionary<string, Guid> _documents = [];

        public SortedDictionary<int, StoredChunk> Chunks { get; } = [];

        public int DocumentsCreated { get; private set; }

        public DocumentStatus? Status { get; private set; }

        public string? Error { get; private set; }

        public Task<Guid> GetOrCreateDocumentAsync(string title, string sourceUrl, CancellationToken cancellationToken = default)
        {
            if (!_documents.TryGetValue(sourceUrl, out var id))
            {
                id = Guid.NewGuid();
                _documents[sourceUrl] = id;
                DocumentsCreated++;
            }

            return Task.FromResult(id);
        }

        public Task SetDocumentStatusAsync(Guid documentId, DocumentStatus status, string? error = null, CancellationToken cancellationToken = default)
        {
            Status = status;
            Error = error;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyDictionary<int, string>> GetChunkHashesAsync(Guid documentId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<int, string>>(Chunks.ToDictionary(c => c.Key, c => c.Value.ContentHash));

        public Task UpsertChunksAsync(Guid documentId, IReadOnlyList<StoredChunk> chunks, CancellationToken cancellationToken = default)
        {
            foreach (var chunk in chunks)
            {
                Chunks[chunk.Index] = chunk;
            }

            return Task.CompletedTask;
        }

        public Task<int> DeleteChunksFromAsync(Guid documentId, int firstIndex, CancellationToken cancellationToken = default)
        {
            var stale = Chunks.Keys.Where(k => k >= firstIndex).ToList();
            stale.ForEach(k => Chunks.Remove(k));
            return Task.FromResult(stale.Count);
        }
    }
}
