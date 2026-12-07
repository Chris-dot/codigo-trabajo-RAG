using Rag.Core.Evaluation;

namespace Rag.UnitTests.Evaluation;

public class RetrievalMetricsTests
{
    private static readonly string[] Ranked = ["159", "160", "161", "162", "163"];

    [Theory]
    [InlineData(1, 0.0)]
    [InlineData(3, 1.0)]
    [InlineData(5, 1.0)]
    public void Recall_counts_the_relevant_article_once_it_is_within_k(int k, double expected)
    {
        Assert.Equal(expected, RetrievalMetrics.RecallAtK(Ranked, ["161"], k));
    }

    [Fact]
    public void Recall_is_partial_when_only_some_relevant_articles_are_found()
    {
        Assert.Equal(0.5, RetrievalMetrics.RecallAtK(Ranked, ["162", "201"], k: 5));
    }

    [Theory]
    [InlineData("159", 1.0)]
    [InlineData("161", 1.0 / 3)]
    [InlineData("999", 0.0)]
    public void Reciprocal_rank_is_one_over_the_first_relevant_position(string relevant, double expected)
    {
        Assert.Equal(expected, RetrievalMetrics.ReciprocalRank(Ranked, [relevant], maxRank: 10), precision: 10);
    }

    [Fact]
    public void Reciprocal_rank_ignores_hits_past_the_cutoff()
    {
        Assert.Equal(0.0, RetrievalMetrics.ReciprocalRank(Ranked, ["163"], maxRank: 4));
    }

    [Fact]
    public void Several_chunks_of_one_article_count_as_one_result()
    {
        Assert.Equal(["161", "159", "160"], RetrievalMetrics.UniqueInOrder(["161", "161", "159", "161", "160"]));
    }
}
