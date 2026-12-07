using System.Text.Json;
using Npgsql;
using Pgvector;
using Rag.Core.Abstractions;
using Rag.Core.Models;
using Rag.Core.Retrieval;

namespace Rag.Infrastructure.Retrieval;

/// <summary>
/// Vector, keyword and hybrid search over the <c>chunks</c> table (see ADR 0002).
/// </summary>
public sealed class PostgresRetriever(NpgsqlDataSource dataSource, IEmbedder embedder, RetrievalOptions? options = null)
    : IRetriever
{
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

        return mode switch
        {
            RetrievalMode.Vector => await VectorSearchAsync(query, topK, cancellationToken),
            RetrievalMode.Keyword => await KeywordSearchAsync(query, topK, cancellationToken),
            _ => await HybridSearchAsync(query, topK, cancellationToken),
        };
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

        return ReciprocalRankFusion
            .Fuse([vector.Select(r => r.Chunk.Id).ToList(), keyword.Select(r => r.Chunk.Id).ToList()], _options.RrfK)
            .Take(topK)
            .Select(f => new RetrievedChunk(chunksById[f.Key], f.Score))
            .ToList();
    }

    private async Task<IReadOnlyList<RetrievedChunk>> VectorSearchAsync(string query, int limit, CancellationToken cancellationToken)
    {
        var embedding = await embedder.EmbedQueryAsync(query, cancellationToken);

        // <=> is cosine distance; the HNSW index on chunks.embedding serves this ORDER BY.
        await using var command = dataSource.CreateCommand(
            """
            select id, document_id, content, metadata::text, 1 - (embedding <=> $1) as score
            from chunks
            where embedding is not null
            order by embedding <=> $1
            limit $2
            """);
        command.Parameters.AddWithValue(new Vector(embedding));
        command.Parameters.AddWithValue(limit);

        return await ReadAsync(command, cancellationToken);
    }

    private async Task<IReadOnlyList<RetrievedChunk>> KeywordSearchAsync(string query, int limit, CancellationToken cancellationToken)
    {
        // Questions are full sentences, so requiring every word (plainto_tsquery / websearch_to_tsquery)
        // would rarely match. Instead the question is stemmed with the Spanish dictionary, stop words
        // drop out, and the remaining stems are OR-ed; ts_rank_cd then favors chunks matching more of them.
        await using var command = dataSource.CreateCommand(
            """
            with q as (
                select to_tsquery('simple', coalesce(array_to_string(array(
                    select quote_literal(lexeme)
                    from unnest(tsvector_to_array(to_tsvector('spanish', $1))) as lexeme
                ), ' | '), '')) as query
            )
            select c.id, c.document_id, c.content, c.metadata::text, ts_rank_cd(c.tsv, q.query) as score
            from chunks c, q
            where c.tsv @@ q.query
            order by score desc, c.chunk_index
            limit $2
            """);
        command.Parameters.AddWithValue(query);
        command.Parameters.AddWithValue(limit);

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
            results.Add(new RetrievedChunk(chunk, Convert.ToDouble(reader.GetValue(4), System.Globalization.CultureInfo.InvariantCulture)));
        }

        return results;
    }
}
