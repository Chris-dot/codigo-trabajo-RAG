namespace Rag.Infrastructure.Retrieval;

public sealed record RetrievalOptions
{
    /// <summary>Results taken from each method before fusing them.</summary>
    public int CandidatesPerMethod { get; init; } = 20;

    /// <summary>The k in 1 / (k + rank) for Reciprocal Rank Fusion.</summary>
    public int RrfK { get; init; } = Core.Retrieval.ReciprocalRankFusion.DefaultK;
}
