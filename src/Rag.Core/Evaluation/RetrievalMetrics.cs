namespace Rag.Core.Evaluation;

/// <summary>
/// Standard retrieval metrics over a ranked list of article ids (best first, duplicates removed).
/// </summary>
public static class RetrievalMetrics
{
    /// <summary>Share of the relevant articles that appear in the first <paramref name="k"/> results.</summary>
    public static double RecallAtK(IReadOnlyList<string> ranked, IReadOnlyCollection<string> relevant, int k)
    {
        ArgumentNullException.ThrowIfNull(ranked);
        ArgumentNullException.ThrowIfNull(relevant);
        ArgumentOutOfRangeException.ThrowIfLessThan(k, 1);

        if (relevant.Count == 0)
        {
            return 0;
        }

        return ranked.Take(k).Count(relevant.Contains) / (double)relevant.Count;
    }

    /// <summary>1 / rank of the first relevant article, or 0 if none appears in the first <paramref name="maxRank"/>.</summary>
    public static double ReciprocalRank(IReadOnlyList<string> ranked, IReadOnlyCollection<string> relevant, int maxRank)
    {
        ArgumentNullException.ThrowIfNull(ranked);
        ArgumentNullException.ThrowIfNull(relevant);

        for (var i = 0; i < Math.Min(maxRank, ranked.Count); i++)
        {
            if (relevant.Contains(ranked[i]))
            {
                return 1.0 / (i + 1);
            }
        }

        return 0;
    }

    /// <summary>Keeps the first occurrence of each id: several chunks of one article count as one result.</summary>
    public static IReadOnlyList<string> UniqueInOrder(IEnumerable<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);

        var seen = new HashSet<string>(StringComparer.Ordinal);
        return ids.Where(seen.Add).ToList();
    }
}
