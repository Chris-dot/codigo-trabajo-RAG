using Rag.Core.Models;

namespace Rag.Core.Abstractions;

/// <summary>Persists documents and their embedded chunks.</summary>
public interface IChunkStore
{
    /// <summary>Returns the document with this source URL, creating it if needed.</summary>
    Task<Guid> GetOrCreateDocumentAsync(string title, string sourceUrl, CancellationToken cancellationToken = default);

    Task SetDocumentStatusAsync(Guid documentId, DocumentStatus status, string? error = null, CancellationToken cancellationToken = default);

    /// <summary>Content hash of each stored chunk, by chunk index.</summary>
    Task<IReadOnlyDictionary<int, string>> GetChunkHashesAsync(Guid documentId, CancellationToken cancellationToken = default);

    /// <summary>Inserts chunks, replacing any stored chunk with the same index.</summary>
    Task UpsertChunksAsync(Guid documentId, IReadOnlyList<StoredChunk> chunks, CancellationToken cancellationToken = default);

    /// <summary>Deletes chunks with index ≥ <paramref name="firstIndex"/> (the document got shorter). Returns how many.</summary>
    Task<int> DeleteChunksFromAsync(Guid documentId, int firstIndex, CancellationToken cancellationToken = default);
}
