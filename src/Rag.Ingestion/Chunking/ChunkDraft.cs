using Rag.Core.Models;

namespace Rag.Ingestion.Chunking;

/// <summary>A chunk ready to be embedded and stored.</summary>
/// <param name="Index">Position in the document; unique per document.</param>
/// <param name="Content">Text that gets embedded and indexed, including its context header.</param>
/// <param name="ContentHash">SHA-256 of <paramref name="Content"/>, used to skip unchanged chunks on re-ingestion.</param>
public sealed record ChunkDraft(int Index, string Content, string ContentHash, ChunkMetadata Metadata);
