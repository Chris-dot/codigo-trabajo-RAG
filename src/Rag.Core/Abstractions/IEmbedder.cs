namespace Rag.Core.Abstractions;

/// <summary>
/// Turns text into vectors. Queries and passages are separate methods because
/// e5-family models expect different prefixes ("query: " vs "passage: ").
/// </summary>
public interface IEmbedder
{
    /// <summary>Vector size; must match the <c>vector(n)</c> column in Postgres.</summary>
    int Dimensions { get; }

    Task<float[]> EmbedQueryAsync(string query, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<float[]>> EmbedPassagesAsync(
        IReadOnlyList<string> passages,
        CancellationToken cancellationToken = default);
}
