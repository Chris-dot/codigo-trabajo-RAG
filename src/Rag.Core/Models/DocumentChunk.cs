namespace Rag.Core.Models;

/// <summary>Where a chunk came from in the Código del Trabajo. Drives citations.</summary>
public sealed record ChunkMetadata(
    string? Libro,
    string? Titulo,
    string? Capitulo,
    string? Parrafo,
    string? Articulo,
    int? Pagina,
    string? SourceUrl);

public sealed record DocumentChunk(
    Guid Id,
    Guid DocumentId,
    string Content,
    ChunkMetadata Metadata);

/// <summary>A chunk returned by retrieval, with the score that ranked it.</summary>
public sealed record RetrievedChunk(DocumentChunk Chunk, double Score);
