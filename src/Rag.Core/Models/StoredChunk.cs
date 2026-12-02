namespace Rag.Core.Models;

/// <summary>A chunk with its embedding, ready to be written to the vector store.</summary>
/// <param name="Index">Position in the document; unique per document.</param>
/// <param name="ContentHash">SHA-256 of <paramref name="Content"/>; unchanged hashes are not re-embedded.</param>
public sealed record StoredChunk(
    int Index,
    string Content,
    string ContentHash,
    ChunkMetadata Metadata,
    float[] Embedding);
