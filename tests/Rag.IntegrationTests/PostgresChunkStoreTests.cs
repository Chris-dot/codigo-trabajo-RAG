using Npgsql;
using Rag.Core.Models;
using Rag.Infrastructure.Persistence;

namespace Rag.IntegrationTests;

public class PostgresChunkStoreTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private readonly PostgresChunkStore _store = new(postgres.DataSource);

    private static StoredChunk Chunk(int index, string content, float first = 1f)
    {
        var embedding = new float[384];
        embedding[0] = first;
        return new StoredChunk(
            index,
            content,
            $"hash-{content}",
            new ChunkMetadata("LIBRO I", "TITULO V", null, null, "159", 125, "https://example.test"),
            embedding);
    }

    [Fact]
    public async Task Migrations_apply_once_and_then_report_nothing_to_do()
    {
        Assert.Contains("001_initial_schema", postgres.AppliedMigrations);
        Assert.Contains("002_document_source_unique", postgres.AppliedMigrations);

        var secondRun = await new DatabaseMigrator(postgres.DataSource).MigrateAsync();

        Assert.Empty(secondRun);
    }

    [Fact]
    public async Task The_same_source_url_returns_the_same_document()
    {
        var first = await _store.GetOrCreateDocumentAsync("Código", "https://example.test/same");
        var second = await _store.GetOrCreateDocumentAsync("Código (v2)", "https://example.test/same");

        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Upsert_inserts_then_replaces_by_index()
    {
        var documentId = await _store.GetOrCreateDocumentAsync("Código", "https://example.test/upsert");

        await _store.UpsertChunksAsync(documentId, [Chunk(0, "uno"), Chunk(1, "dos")]);
        await _store.UpsertChunksAsync(documentId, [Chunk(1, "dos v2")]);

        var hashes = await _store.GetChunkHashesAsync(documentId);
        Assert.Equal(2, hashes.Count);
        Assert.Equal("hash-uno", hashes[0]);
        Assert.Equal("hash-dos v2", hashes[1]);
    }

    [Fact]
    public async Task Stored_embeddings_and_metadata_are_searchable()
    {
        var documentId = await _store.GetOrCreateDocumentAsync("Código", "https://example.test/search");
        await _store.UpsertChunksAsync(documentId, [Chunk(0, "cerca", first: 1f), Chunk(1, "lejos", first: -1f)]);

        await using var command = postgres.DataSource.CreateCommand(
            """
            select content, metadata->>'articulo'
            from chunks
            where document_id = $1
            order by embedding <=> $2
            limit 1
            """);
        command.Parameters.AddWithValue(documentId);
        command.Parameters.AddWithValue(Chunk(0, "query", first: 1f).Embedding.ToVector());
        await using var reader = await command.ExecuteReaderAsync();

        Assert.True(await reader.ReadAsync());
        Assert.Equal("cerca", reader.GetString(0));
        Assert.Equal("159", reader.GetString(1));
    }

    [Fact]
    public async Task Delete_removes_chunks_past_the_new_end()
    {
        var documentId = await _store.GetOrCreateDocumentAsync("Código", "https://example.test/delete");
        await _store.UpsertChunksAsync(documentId, [Chunk(0, "a"), Chunk(1, "b"), Chunk(2, "c")]);

        var deleted = await _store.DeleteChunksFromAsync(documentId, firstIndex: 1);

        Assert.Equal(2, deleted);
        Assert.Equal([0], (await _store.GetChunkHashesAsync(documentId)).Keys);
    }

    [Fact]
    public async Task Status_updates_respect_the_allowed_values()
    {
        var documentId = await _store.GetOrCreateDocumentAsync("Código", "https://example.test/status");

        await _store.SetDocumentStatusAsync(documentId, DocumentStatus.Failed, "boom");

        await using var command = postgres.DataSource.CreateCommand("select status, error from documents where id = $1");
        command.Parameters.AddWithValue(documentId);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal("failed", reader.GetString(0));
        Assert.Equal("boom", reader.GetString(1));
    }
}

internal static class VectorExtensions
{
    public static Pgvector.Vector ToVector(this float[] values) => new(values);
}
