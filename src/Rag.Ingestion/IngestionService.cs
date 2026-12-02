using Rag.Core.Abstractions;
using Rag.Core.Models;
using Rag.Ingestion.Chunking;

namespace Rag.Ingestion;

public sealed record IngestionResult(Guid DocumentId, int TotalChunks, int Unchanged, int Embedded, int Deleted);

/// <summary>
/// Embeds and stores a document's chunks. Chunks whose content hash is already stored at the
/// same index are skipped, so running it again on an unchanged document embeds nothing.
/// </summary>
public sealed class IngestionService(IEmbedder embedder, IChunkStore store)
{
    public const int DefaultBatchSize = 32;

    public async Task<IngestionResult> IngestAsync(
        string title,
        string sourceUrl,
        IReadOnlyList<ChunkDraft> chunks,
        IProgress<int>? progress = null,
        int batchSize = DefaultBatchSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chunks);
        ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);

        var documentId = await store.GetOrCreateDocumentAsync(title, sourceUrl, cancellationToken);

        try
        {
            var stored = await store.GetChunkHashesAsync(documentId, cancellationToken);
            var changed = chunks
                .Where(c => !stored.TryGetValue(c.Index, out var hash) || hash != c.ContentHash)
                .ToList();

            if (changed.Count > 0)
            {
                await store.SetDocumentStatusAsync(documentId, DocumentStatus.Embedding, cancellationToken: cancellationToken);
            }

            var done = 0;
            foreach (var batch in changed.Chunk(batchSize))
            {
                var vectors = await embedder.EmbedPassagesAsync(batch.Select(c => c.Content).ToList(), cancellationToken);
                var toStore = batch
                    .Select((c, i) => new StoredChunk(c.Index, c.Content, c.ContentHash, c.Metadata, vectors[i]))
                    .ToList();

                await store.UpsertChunksAsync(documentId, toStore, cancellationToken);
                done += batch.Length;
                progress?.Report(done);
            }

            // If the document got shorter, chunks past its new end are stale.
            var deleted = await store.DeleteChunksFromAsync(documentId, chunks.Count, cancellationToken);

            await store.SetDocumentStatusAsync(documentId, DocumentStatus.Ready, cancellationToken: cancellationToken);
            return new IngestionResult(documentId, chunks.Count, chunks.Count - changed.Count, changed.Count, deleted);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await store.SetDocumentStatusAsync(documentId, DocumentStatus.Failed, ex.Message, CancellationToken.None);
            throw;
        }
    }
}
