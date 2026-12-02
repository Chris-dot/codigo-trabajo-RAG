using System.Text.Json;
using Npgsql;
using NpgsqlTypes;
using Pgvector;
using Rag.Core.Abstractions;
using Rag.Core.Models;

namespace Rag.Infrastructure.Persistence;

public sealed class PostgresChunkStore(NpgsqlDataSource dataSource) : IChunkStore
{
    private static readonly JsonSerializerOptions MetadataJson = new(JsonSerializerDefaults.Web);

    public async Task<Guid> GetOrCreateDocumentAsync(string title, string sourceUrl, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceUrl);

        // "do update" (instead of "do nothing") makes RETURNING yield the existing row too.
        await using var command = dataSource.CreateCommand(
            """
            insert into documents (title, source_url, status)
            values ($1, $2, 'queued')
            on conflict (source_url) do update set title = excluded.title, updated_at = now()
            returning id
            """);
        command.Parameters.AddWithValue(title);
        command.Parameters.AddWithValue(sourceUrl);

        return (Guid)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    public async Task SetDocumentStatusAsync(
        Guid documentId,
        DocumentStatus status,
        string? error = null,
        CancellationToken cancellationToken = default)
    {
        await using var command = dataSource.CreateCommand(
            "update documents set status = $2, error = $3, updated_at = now() where id = $1");
        command.Parameters.AddWithValue(documentId);
        command.Parameters.AddWithValue(status.ToString().ToLowerInvariant());
        command.Parameters.Add(new NpgsqlParameter { Value = (object?)error ?? DBNull.Value, NpgsqlDbType = NpgsqlDbType.Text });

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<int, string>> GetChunkHashesAsync(Guid documentId, CancellationToken cancellationToken = default)
    {
        await using var command = dataSource.CreateCommand(
            "select chunk_index, content_hash from chunks where document_id = $1");
        command.Parameters.AddWithValue(documentId);

        var hashes = new Dictionary<int, string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            hashes[reader.GetInt32(0)] = reader.GetString(1);
        }

        return hashes;
    }

    public async Task UpsertChunksAsync(Guid documentId, IReadOnlyList<StoredChunk> chunks, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chunks);
        if (chunks.Count == 0)
        {
            return;
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var batch = new NpgsqlBatch(connection, transaction);

        foreach (var chunk in chunks)
        {
            var command = new NpgsqlBatchCommand(
                """
                insert into chunks (document_id, chunk_index, content, content_hash, metadata, embedding)
                values ($1, $2, $3, $4, $5, $6)
                on conflict (document_id, chunk_index) do update
                set content      = excluded.content,
                    content_hash = excluded.content_hash,
                    metadata     = excluded.metadata,
                    embedding    = excluded.embedding
                """);
            command.Parameters.AddWithValue(documentId);
            command.Parameters.AddWithValue(chunk.Index);
            command.Parameters.AddWithValue(chunk.Content);
            command.Parameters.AddWithValue(chunk.ContentHash);
            command.Parameters.Add(new NpgsqlParameter
            {
                Value = JsonSerializer.Serialize(chunk.Metadata, MetadataJson),
                NpgsqlDbType = NpgsqlDbType.Jsonb,
            });
            command.Parameters.AddWithValue(new Vector(chunk.Embedding));
            batch.BatchCommands.Add(command);
        }

        await batch.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<int> DeleteChunksFromAsync(Guid documentId, int firstIndex, CancellationToken cancellationToken = default)
    {
        await using var command = dataSource.CreateCommand(
            "delete from chunks where document_id = $1 and chunk_index >= $2");
        command.Parameters.AddWithValue(documentId);
        command.Parameters.AddWithValue(firstIndex);

        return await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
