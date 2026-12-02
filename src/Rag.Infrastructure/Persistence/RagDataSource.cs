using Npgsql;
using Pgvector.Npgsql;

namespace Rag.Infrastructure.Persistence;

public static class RagDataSource
{
    /// <summary>Builds a data source that understands pgvector's <c>vector</c> type.</summary>
    public static NpgsqlDataSource Create(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        var builder = new NpgsqlDataSourceBuilder(connectionString);
        builder.UseVector();
        return builder.Build();
    }
}
