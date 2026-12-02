namespace Rag.Infrastructure.Embeddings;

internal static class EmbeddingMath
{
    /// <summary>
    /// Averages the token vectors of one sequence, ignoring padding, then scales the result to unit length.
    /// This is the pooling e5 models were trained with.
    /// </summary>
    /// <param name="hiddenStates">Flattened [sequenceLength × dimensions] output for one sequence.</param>
    /// <param name="attentionMask">1 for real tokens, 0 for padding; length = sequenceLength.</param>
    public static float[] MeanPoolAndNormalize(ReadOnlySpan<float> hiddenStates, ReadOnlySpan<long> attentionMask, int dimensions)
    {
        if (hiddenStates.Length != attentionMask.Length * dimensions)
        {
            throw new ArgumentException("Hidden states do not match the attention mask and dimensions.", nameof(hiddenStates));
        }

        var pooled = new float[dimensions];
        var tokens = 0;

        for (var t = 0; t < attentionMask.Length; t++)
        {
            if (attentionMask[t] == 0)
            {
                continue;
            }

            tokens++;
            var row = hiddenStates.Slice(t * dimensions, dimensions);
            for (var d = 0; d < dimensions; d++)
            {
                pooled[d] += row[d];
            }
        }

        if (tokens == 0)
        {
            return pooled;
        }

        double norm = 0;
        for (var d = 0; d < dimensions; d++)
        {
            pooled[d] /= tokens;
            norm += pooled[d] * pooled[d];
        }

        norm = Math.Sqrt(norm);
        if (norm > 0)
        {
            for (var d = 0; d < dimensions; d++)
            {
                pooled[d] = (float)(pooled[d] / norm);
            }
        }

        return pooled;
    }

    public static double CosineSimilarity(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        if (a.Length != b.Length)
        {
            throw new ArgumentException("Vectors must have the same length.", nameof(b));
        }

        double dot = 0, normA = 0, normB = 0;
        for (var i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
            normA += a[i] * a[i];
            normB += b[i] * b[i];
        }

        return normA == 0 || normB == 0 ? 0 : dot / (Math.Sqrt(normA) * Math.Sqrt(normB));
    }
}
