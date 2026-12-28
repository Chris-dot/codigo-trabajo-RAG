using System.Runtime.CompilerServices;
using Rag.Core.Abstractions;
using Rag.Core.Models;

namespace Rag.UnitTests.Answering;

internal sealed class FakeRetriever(params RetrievedChunk[] chunks) : IRetriever
{
    public int? LastTopK { get; private set; }

    public Task<IReadOnlyList<RetrievedChunk>> RetrieveAsync(string query, int topK, CancellationToken cancellationToken = default) =>
        RetrieveAsync(query, topK, RetrievalMode.Hybrid, cancellationToken);

    public Task<IReadOnlyList<RetrievedChunk>> RetrieveAsync(string query, int topK, RetrievalMode mode, CancellationToken cancellationToken = default)
    {
        LastTopK = topK;
        return Task.FromResult<IReadOnlyList<RetrievedChunk>>(chunks.Take(topK).ToList());
    }

    public static RetrievedChunk Chunk(string articulo, string text, double score = 0.9) => new(
        new DocumentChunk(
            Guid.NewGuid(),
            Guid.NewGuid(),
            $"Código del Trabajo, Art. {articulo} (Libro I)\n{text}",
            new ChunkMetadata("LIBRO I", null, null, null, articulo, 10, "https://www.bcn.cl/leychile/navegar?idNorma=207436")),
        score);
}

/// <summary>Streams a fixed text word by word, or fails, and records what it was asked.</summary>
internal sealed class FakeChatProvider(string name, string? answer = null, Exception? failBeforeStart = null, Exception? failAfterFirst = null)
    : IChatProvider
{
    public string Name => name;

    public int Calls { get; private set; }

    public IReadOnlyList<ChatMessage>? LastMessages { get; private set; }

    public async IAsyncEnumerable<ChatDelta> StreamAsync(
        IReadOnlyList<ChatMessage> messages,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        Calls++;
        LastMessages = messages;
        await Task.Yield();

        if (failBeforeStart is not null)
        {
            throw failBeforeStart;
        }

        var first = true;
        foreach (var word in (answer ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return new ChatDelta(name, first ? word : " " + word);
            if (first && failAfterFirst is not null)
            {
                throw failAfterFirst;
            }

            first = false;
        }
    }
}
