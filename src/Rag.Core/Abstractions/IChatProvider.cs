using Rag.Core.Models;

namespace Rag.Core.Abstractions;

/// <summary>
/// An LLM that streams an answer token by token. Implemented by Groq and Gemini,
/// and composed by a fallback provider that switches on 429 / 5xx / timeout.
/// </summary>
public interface IChatProvider
{
    /// <summary>Provider name, used in logs and telemetry (e.g. "groq", "gemini").</summary>
    string Name { get; }

    IAsyncEnumerable<string> StreamAsync(
        IReadOnlyList<ChatMessage> messages,
        CancellationToken cancellationToken = default);
}
