using Rag.Core.Models;

namespace Rag.Core.Abstractions;

/// <summary>Finds the chunks most relevant to a question.</summary>
public interface IRetriever
{
    Task<IReadOnlyList<RetrievedChunk>> RetrieveAsync(
        string query,
        int topK,
        CancellationToken cancellationToken = default);
}
