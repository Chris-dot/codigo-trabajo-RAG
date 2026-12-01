using Rag.Core.Retrieval;

namespace Rag.UnitTests.Retrieval;

public class ReciprocalRankFusionTests
{
    [Fact]
    public void Items_found_by_both_searches_rank_above_items_found_by_one()
    {
        string[] vector = ["a", "b", "c"];
        string[] keyword = ["b", "c", "d"];

        var fused = ReciprocalRankFusion.Fuse([vector, keyword]);

        Assert.Equal(["b", "c", "a", "d"], fused.Select(r => r.Key));
    }

    [Fact]
    public void Score_is_the_sum_of_reciprocal_ranks()
    {
        string[] first = ["a", "b"];
        string[] second = ["b"];

        var fused = ReciprocalRankFusion.Fuse([first, second], k: 60);

        var b = fused.Single(r => r.Key == "b");
        Assert.Equal(1.0 / 62 + 1.0 / 61, b.Score, precision: 10);
    }

    [Fact]
    public void Duplicate_within_one_list_counts_only_at_its_best_rank()
    {
        string[] ranking = ["a", "a", "b"];

        var fused = ReciprocalRankFusion.Fuse([ranking], k: 60);

        Assert.Equal(1.0 / 61, fused.Single(r => r.Key == "a").Score, precision: 10);
        Assert.Equal(1.0 / 63, fused.Single(r => r.Key == "b").Score, precision: 10);
    }

    [Fact]
    public void No_rankings_returns_empty_result()
    {
        var fused = ReciprocalRankFusion.Fuse(Array.Empty<IReadOnlyList<string>>());

        Assert.Empty(fused);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Non_positive_k_is_rejected(int k)
    {
        string[] ranking = ["a"];

        Assert.Throws<ArgumentOutOfRangeException>(() => ReciprocalRankFusion.Fuse([ranking], k));
    }
}
