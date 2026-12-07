namespace Rag.Core.Retrieval;

/// <summary>
/// Merges several ranked lists (e.g. vector search and keyword search) into one.
/// Each item scores Σ weight / (k + rank) over the lists it appears in, with rank starting at 1.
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
        return Fuse(rankings.Select(r => (r, 1.0)), k);
    }

    /// <summary>Weighted variant: a list with weight 0.5 contributes half as much as one with weight 1.</summary>
    public static IReadOnlyList<(TKey Key, double Score)> Fuse<TKey>(
        IEnumerable<(IReadOnlyList<TKey> Ranking, double Weight)> rankings,
        int k = DefaultK)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(rankings);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(k);

        var scores = new Dictionary<TKey, double>();

        foreach (var (ranking, weight) in rankings)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(weight);

            // An item repeated inside one list only counts at its best (first) rank.
            var seen = new HashSet<TKey>();
            for (var i = 0; i < ranking.Count; i++)
            {
                var key = ranking[i];
                if (!seen.Add(key))
                {
                    continue;
                }

                scores[key] = scores.GetValueOrDefault(key) + weight / (k + i + 1);
            }
        }

        return scores
            .OrderByDescending(pair => pair.Value)
            .Select(pair => (pair.Key, pair.Value))
            .ToList();
    }
}
