using Rag.Infrastructure.Persistence;

namespace Rag.UnitTests.Infrastructure;

public class DatabaseMigratorTests
{
    [Fact]
    public void Migrations_are_embedded_and_ordered_by_name()
    {
        var versions = DatabaseMigrator.LoadMigrations().Select(m => m.Version).ToList();

        Assert.Contains("001_initial_schema", versions);
        Assert.Contains("002_document_source_unique", versions);
        Assert.Equal(versions.Order(StringComparer.Ordinal), versions);
    }

    [Fact]
    public void Every_migration_is_written_to_be_idempotent()
    {
        // The Docker init script and the runner may both apply a migration, so each statement must tolerate re-runs.
        foreach (var (version, sql) in DatabaseMigrator.LoadMigrations())
        {
            var creates = sql.Split('\n')
                .Select(l => l.Trim().ToLowerInvariant())
                .Where(l => l.StartsWith("create ", StringComparison.Ordinal));

            Assert.All(creates, line => Assert.True(
                line.Contains("if not exists", StringComparison.Ordinal),
                $"{version}: '{line}' should use IF NOT EXISTS."));
        }
    }
}
