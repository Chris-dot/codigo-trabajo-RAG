using Rag.Core.Models;

namespace Rag.Core.Abstractions;

/// <summary>How chunks are found: by meaning, by words, or both combined.</summary>
public enum RetrievalMode
{
    /// <summary>Cosine similarity between the question's embedding and each chunk's embedding.</summary>
    Vector,

    /// <summary>Postgres full-text search with the Spanish dictionary.</summary>
    Keyword,

    /// <summary>Vector and keyword results merged with Reciprocal Rank Fusion.</summary>
    Hybrid,
}

/// <summary>Finds the chunks most relevant to a question.</summary>
public interface IRetriever
{
    /// <summary>Retrieves with the default mode (hybrid).</summary>
    Task<IReadOnlyList<RetrievedChunk>> RetrieveAsync(
        string query,
        int topK,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RetrievedChunk>> RetrieveAsync(
        string query,
        int topK,
        RetrievalMode mode,
        CancellationToken cancellationToken = default);
}
