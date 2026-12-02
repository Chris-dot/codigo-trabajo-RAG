using System.Reflection;
using Npgsql;

namespace Rag.Infrastructure.Persistence;

/// <summary>
/// Applies the SQL files in <c>db/migrations</c> (embedded in this assembly) in name order,
/// recording each one in <c>schema_migrations</c>. Works the same on local Docker, Supabase and Neon.
/// </summary>
public sealed class DatabaseMigrator(NpgsqlDataSource dataSource)
{
    private const string ResourcePrefix = "Migrations.";

    /// <summary>Applies pending migrations and returns the names of those applied.</summary>
    public async Task<IReadOnlyList<string>> MigrateAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);

        await using (var create = new NpgsqlCommand(
            """
            create table if not exists schema_migrations (
                version     text primary key,
                applied_at  timestamptz not null default now()
            )
            """,
            connection))
        {
            await create.ExecuteNonQueryAsync(cancellationToken);
        }

        var applied = new HashSet<string>(StringComparer.Ordinal);
        await using (var select = new NpgsqlCommand("select version from schema_migrations", connection))
        await using (var reader = await select.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                applied.Add(reader.GetString(0));
            }
        }

        var newlyApplied = new List<string>();
        foreach (var (version, sql) in LoadMigrations())
        {
            if (applied.Contains(version))
            {
                continue;
            }

            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using (var migrate = new NpgsqlCommand(sql, connection, transaction))
            {
                await migrate.ExecuteNonQueryAsync(cancellationToken);
            }

            await using (var record = new NpgsqlCommand(
                "insert into schema_migrations (version) values ($1)", connection, transaction))
            {
                record.Parameters.AddWithValue(version);
                await record.ExecuteNonQueryAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
            newlyApplied.Add(version);
        }

        // New types (vector) created by a migration must be loaded before they can be used as parameters.
        if (newlyApplied.Count > 0)
        {
            await connection.ReloadTypesAsync(cancellationToken);
        }

        return newlyApplied;
    }

    internal static IReadOnlyList<(string Version, string Sql)> LoadMigrations()
    {
        var assembly = typeof(DatabaseMigrator).Assembly;
        return assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal) && name.EndsWith(".sql", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .Select(name => (Path.GetFileNameWithoutExtension(name[ResourcePrefix.Length..]), Read(assembly, name)))
            .ToList();
    }

    private static string Read(Assembly assembly, string resourceName)
    {
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Migration resource '{resourceName}' not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
