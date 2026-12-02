using Npgsql;
using Rag.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace Rag.IntegrationTests;

/// <summary>A throwaway Postgres with pgvector (same image as docker-compose), migrated once per test class.</summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder()
        .WithImage("pgvector/pgvector:pg16")
        .Build();

    public NpgsqlDataSource DataSource { get; private set; } = null!;

    public IReadOnlyList<string> AppliedMigrations { get; private set; } = [];

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        DataSource = RagDataSource.Create(_container.GetConnectionString());
        AppliedMigrations = await new DatabaseMigrator(DataSource).MigrateAsync();

        // pgvector's type was created by the migration; a fresh data source picks it up on first use.
        await DataSource.DisposeAsync();
        DataSource = RagDataSource.Create(_container.GetConnectionString());
    }

    public async Task DisposeAsync()
    {
        await DataSource.DisposeAsync();
        await _container.DisposeAsync();
    }
}
