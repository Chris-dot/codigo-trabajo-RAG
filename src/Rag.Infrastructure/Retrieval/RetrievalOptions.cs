namespace Rag.Infrastructure.Retrieval;

public sealed record RetrievalOptions
{
    /// <summary>Results taken from each method before fusing them.</summary>
    public int CandidatesPerMethod { get; init; } = 20;

    /// <summary>The k in weight / (k + rank) for Reciprocal Rank Fusion.</summary>
    public int RrfK { get; init; } = Core.Retrieval.ReciprocalRankFusion.DefaultK;

    /// <summary>Weight of the vector list in the fusion.</summary>
    public double VectorWeight { get; init; } = 1.0;

    /// <summary>
    /// Weight of the keyword (BM25) list in the fusion. 0.5 gave the best Recall@1 and MRR on the
    /// golden set (ADR 0004); 1.0 let common-word matches push good vector results down.
    /// </summary>
    public double KeywordWeight { get; init; } = 0.5;

    /// <summary>When the question names an article ("artículo 22"), return that article first.</summary>
    public bool UseArticleLookup { get; init; } = true;

    /// <summary>BM25 term-frequency saturation.</summary>
    public double Bm25K1 { get; init; } = 1.2;

    /// <summary>BM25 length normalization (0 = none, 1 = full).</summary>
    public double Bm25B { get; init; } = 0.75;
}
