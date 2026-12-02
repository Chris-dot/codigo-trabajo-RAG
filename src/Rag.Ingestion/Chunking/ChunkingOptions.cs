namespace Rag.Ingestion.Chunking;

public sealed record ChunkingOptions
{
    /// <summary>
    /// Maximum words in a chunk body. Spanish runs at roughly 1.3 tokens per word with the
    /// e5 tokenizer, so 350 words stays near the 400–500 token target and under e5's 512 limit.
    /// </summary>
    public int MaxWords { get; init; } = 350;

    /// <summary>Words repeated from the end of the previous chunk when an article is split.</summary>
    public int OverlapWords { get; init; } = 40;

    /// <summary>Stored in each chunk's metadata so citations can link back to the source.</summary>
    public string? SourceUrl { get; init; } = "https://www.bcn.cl/leychile/navegar?idNorma=207436";

    public void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxWords, 50);
        ArgumentOutOfRangeException.ThrowIfNegative(OverlapWords);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(OverlapWords, MaxWords / 2);
    }
}
