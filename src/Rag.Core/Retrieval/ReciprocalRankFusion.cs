namespace Rag.Core.Retrieval;

/// <summary>
/// Merges several ranked lists (e.g. vector search and keyword search) into one.
/// Each item scores Σ 1 / (k + rank) over the lists it appears in, with rank starting at 1.
/// </summary>
public static class ReciprocalRankFusion
{
    /// <summary>The constant from the original RRF paper (Cormack et al., 2009).</summary>
    public const int DefaultK = 60;

    public static IReadOnlyList<(TKey Key, double Score)> Fuse<TKey>(
        IEnumerable<IReadOnlyList<TKey>> rankings,
        int k = DefaultK)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(rankings);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(k);

        var scores = new Dictionary<TKey, double>();

        foreach (var ranking in rankings)
        {
            // An item repeated inside one list only counts at its best (first) rank.
            var seen = new HashSet<TKey>();
            for (var i = 0; i < ranking.Count; i++)
            {
                var key = ranking[i];
                if (!seen.Add(key))
                {
                    continue;
                }

                scores[key] = scores.GetValueOrDefault(key) + 1.0 / (k + i + 1);
            }
        }

        return scores
            .OrderByDescending(pair => pair.Value)
            .Select(pair => (pair.Key, pair.Value))
            .ToList();
    }
}
