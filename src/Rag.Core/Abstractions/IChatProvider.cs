using Rag.Core.Models;

namespace Rag.Core.Abstractions;

/// <summary>A piece of a streamed answer, with the provider that produced it.</summary>
public sealed record ChatDelta(string Provider, string Text);

/// <summary>
/// An LLM that streams an answer token by token. Implemented for Groq and Gemini through their
/// OpenAI-compatible APIs, and composed by a fallback provider that switches on 429 / 5xx / timeout.
/// </summary>
public interface IChatProvider
{
    /// <summary>Provider name, used in logs and telemetry (e.g. "groq", "gemini").</summary>
    string Name { get; }

    IAsyncEnumerable<ChatDelta> StreamAsync(
        IReadOnlyList<ChatMessage> messages,
        CancellationToken cancellationToken = default);
}

/// <summary>No configured provider could produce an answer.</summary>
public sealed class ChatUnavailableException(string message, IReadOnlyList<Exception> failures)
    : Exception(message, failures.Count == 1 ? failures[0] : new AggregateException(failures))
{
    public IReadOnlyList<Exception> Failures { get; } = failures;
}
