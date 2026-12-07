using System.Globalization;
using System.Text.Json;
using Npgsql;
using Pgvector;
using Rag.Core.Abstractions;
using Rag.Core.Models;
using Rag.Core.Retrieval;

namespace Rag.Infrastructure.Retrieval;

/// <summary>
/// Vector, keyword (BM25) and hybrid search over the <c>chunks</c> table (see ADR 0002).
/// </summary>
public sealed class PostgresRetriever(NpgsqlDataSource dataSource, IEmbedder embedder, RetrievalOptions? options = null)
    : IRetriever
{
    private const string ChunkColumns = "c.id, c.document_id, c.content, c.metadata::text";

    private static readonly JsonSerializerOptions MetadataJson = new(JsonSerializerDefaults.Web);

    private readonly RetrievalOptions _options = options ?? new RetrievalOptions();

    public Task<IReadOnlyList<RetrievedChunk>> RetrieveAsync(string query, int topK, CancellationToken cancellationToken = default) =>
        RetrieveAsync(query, topK, RetrievalMode.Hybrid, cancellationToken);

    public async Task<IReadOnlyList<RetrievedChunk>> RetrieveAsync(
        string query,
        int topK,
        RetrievalMode mode,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        ArgumentOutOfRangeException.ThrowIfLessThan(topK, 1);

        var searched = mode switch
        {
            RetrievalMode.Vector => await VectorSearchAsync(query, topK, cancellationToken),
            RetrievalMode.Keyword => await KeywordSearchAsync(query, topK, cancellationToken),
            _ => await HybridSearchAsync(query, topK, cancellationToken),
        };

        if (!_options.UseArticleLookup || ArticleReference.Parse(query) is not { Count: > 0 } articles)
        {
            return searched;
        }

        // Named articles go first; search results fill the remaining slots.
        var named = await ArticleLookupAsync(articles, cancellationToken);
        var namedIds = named.Select(r => r.Chunk.Id).ToHashSet();
        return named.Concat(searched.Where(r => !namedIds.Contains(r.Chunk.Id))).Take(topK).ToList();
    }

    private async Task<IReadOnlyList<RetrievedChunk>> HybridSearchAsync(string query, int topK, CancellationToken cancellationToken)
    {
        var candidates = Math.Max(topK, _options.CandidatesPerMethod);
        var vectorTask = VectorSearchAsync(query, candidates, cancellationToken);
        var keywordTask = KeywordSearchAsync(query, candidates, cancellationToken);
        var vector = await vectorTask;
        var keyword = await keywordTask;

        var chunksById = vector.Concat(keyword)
            .GroupBy(r => r.Chunk.Id)
            .ToDictionary(g => g.Key, g => g.First().Chunk);

        IReadOnlyList<Guid> vectorIds = vector.Select(r => r.Chunk.Id).ToList();
        IReadOnlyList<Guid> keywordIds = keyword.Select(r => r.Chunk.Id).ToList();

        return ReciprocalRankFusion
            .Fuse([(vectorIds, _options.VectorWeight), (keywordIds, _options.KeywordWeight)], _options.RrfK)
            .Take(topK)
            .Select(f => new RetrievedChunk(chunksById[f.Key], f.Score))
            .ToList();
    }

    private async Task<IReadOnlyList<RetrievedChunk>> VectorSearchAsync(string query, int limit, CancellationToken cancellationToken)
    {
        var embedding = await embedder.EmbedQueryAsync(query, cancellationToken);

        // <=> is cosine distance; the HNSW index on chunks.embedding serves this ORDER BY.
        await using var command = dataSource.CreateCommand(
            $"""
            select {ChunkColumns}, 1 - (c.embedding <=> $1) as score
            from chunks c
            where c.embedding is not null
            order by c.embedding <=> $1
            limit $2
            """);
        command.Parameters.AddWithValue(new Vector(embedding));
        command.Parameters.AddWithValue(limit);

        return await ReadAsync(command, cancellationToken);
    }

    /// <summary>
    /// BM25 over the Spanish <c>tsvector</c> column. Postgres' own ts_rank has no inverse document
    /// frequency, so words that appear in hundreds of chunks ("trabajador", "empleador") would count
    /// as much as rare, telling ones ("finiquito"). Here each query stem is weighted by its IDF and
    /// its term frequency is saturated and length-normalized, as in Robertson's BM25.
    /// Document length is the chunk's number of distinct stems, an approximation of its word count.
    /// </summary>
    private async Task<IReadOnlyList<RetrievedChunk>> KeywordSearchAsync(string query, int limit, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            $"""
            with terms as (
                select distinct lexeme
                from unnest(tsvector_to_array(to_tsvector('spanish', $1))) as lexeme
            ),
            any_term as (
                select to_tsquery('simple', coalesce(string_agg(quote_literal(lexeme), ' | '), '')) as tsq
                from terms
            ),
            corpus as (
                select count(*)::float8 as n, avg(length(tsv))::float8 as avg_len
                from chunks
            ),
            document_frequency as (
                select t.lexeme,
                       (select count(*) from chunks d where d.tsv @@ to_tsquery('simple', quote_literal(t.lexeme)))::float8 as n_docs
                from terms t
            ),
            scored as (
                select c.id,
                       sum(
                           ln(1 + (corpus.n - df.n_docs + 0.5) / (df.n_docs + 0.5))
                           * (tf.tf * ($3 + 1))
                           / (tf.tf + $3 * (1 - $4 + $4 * length(c.tsv) / corpus.avg_len))
                       ) as score
                from chunks c
                cross join any_term
                cross join corpus
                cross join lateral (
                    select u.lexeme, coalesce(array_length(u.positions, 1), 1)::float8 as tf
                    from unnest(c.tsv) as u
                ) tf
                join document_frequency df on df.lexeme = tf.lexeme
                where c.tsv @@ any_term.tsq
                group by c.id
            )
            select {ChunkColumns}, s.score
            from scored s
            join chunks c on c.id = s.id
            order by s.score desc, c.chunk_index
            limit $2
            """);
        command.Parameters.AddWithValue(query);
        command.Parameters.AddWithValue(limit);
        command.Parameters.AddWithValue(_options.Bm25K1);
        command.Parameters.AddWithValue(_options.Bm25B);

        return await ReadAsync(command, cancellationToken);
    }

    private async Task<IReadOnlyList<RetrievedChunk>> ArticleLookupAsync(IReadOnlyList<string> articles, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            $"""
            select {ChunkColumns}, 1.0::float8 as score
            from chunks c
            where c.metadata->>'articulo' = any($1)
            order by array_position($1, c.metadata->>'articulo'), c.chunk_index
            """);
        command.Parameters.AddWithValue(articles.ToArray());

        return await ReadAsync(command, cancellationToken);
    }

    private static async Task<IReadOnlyList<RetrievedChunk>> ReadAsync(NpgsqlCommand command, CancellationToken cancellationToken)
    {
        var results = new List<RetrievedChunk>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var metadata = JsonSerializer.Deserialize<ChunkMetadata>(reader.GetString(3), MetadataJson)
                ?? throw new InvalidOperationException("Chunk metadata is empty.");
            var chunk = new DocumentChunk(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), metadata);
            results.Add(new RetrievedChunk(chunk, Convert.ToDouble(reader.GetValue(4), CultureInfo.InvariantCulture)));
        }

        return results;
    }
}
