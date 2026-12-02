using Rag.Infrastructure.Embeddings;

namespace Rag.UnitTests.Infrastructure;

public class EmbeddingMathTests
{
    [Fact]
    public void Mean_pooling_ignores_padding_tokens()
    {
        // Two real tokens and one padding token, 2 dimensions each.
        float[] hidden = [1, 3, 3, 5, 100, 100];
        long[] mask = [1, 1, 0];

        var pooled = EmbeddingMath.MeanPoolAndNormalize(hidden, mask, dimensions: 2);

        // Mean is (2, 4); normalized: (2, 4) / sqrt(20).
        Assert.Equal(2 / Math.Sqrt(20), pooled[0], precision: 6);
        Assert.Equal(4 / Math.Sqrt(20), pooled[1], precision: 6);
    }

    [Fact]
    public void Pooled_vectors_have_unit_length()
    {
        float[] hidden = [0.3f, -1.2f, 2.5f, 0.7f, 0.1f, -0.4f];
        long[] mask = [1, 1];

        var pooled = EmbeddingMath.MeanPoolAndNormalize(hidden, mask, dimensions: 3);

        Assert.Equal(1.0, Math.Sqrt(pooled.Sum(x => x * x)), precision: 6);
    }

    [Fact]
    public void Mismatched_shapes_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => EmbeddingMath.MeanPoolAndNormalize(new float[5], new long[2], dimensions: 3));
    }

    [Fact]
    public void Cosine_similarity_of_identical_and_orthogonal_vectors()
    {
        Assert.Equal(1.0, EmbeddingMath.CosineSimilarity([1, 2, 3], [2, 4, 6]), precision: 10);
        Assert.Equal(0.0, EmbeddingMath.CosineSimilarity([1, 0], [0, 1]), precision: 10);
    }
}
