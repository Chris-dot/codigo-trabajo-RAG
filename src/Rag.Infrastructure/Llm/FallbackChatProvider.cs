using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using Rag.Core.Abstractions;
using Rag.Core.Models;

namespace Rag.Infrastructure.Llm;

/// <summary>
/// Tries providers in order (Groq, then Gemini). A provider that fails before sending its first
/// token is skipped: rate limit, server error, timeout, open circuit or a bad key. Once tokens
/// have been streamed to the user, a failure is passed on instead, since switching providers
/// mid-answer would mix two different texts.
/// </summary>
public sealed class FallbackChatProvider(IReadOnlyList<IChatProvider> providers, ILogger<FallbackChatProvider> logger)
    : IChatProvider
{
    public string Name => string.Join('>', providers.Select(p => p.Name));

    public IReadOnlyList<IChatProvider> Providers => providers;

    public async IAsyncEnumerable<ChatDelta> StreamAsync(
        IReadOnlyList<ChatMessage> messages,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (providers.Count == 0)
        {
            throw new ChatUnavailableException("No LLM provider is configured. Set Llm:Groq:ApiKey or Llm:Gemini:ApiKey.", []);
        }

        var failures = new List<Exception>();
        foreach (var provider in providers)
        {
            await using var enumerator = provider.StreamAsync(messages, cancellationToken).GetAsyncEnumerator(cancellationToken);
            var started = false;

            while (true)
            {
                bool hasNext;
                try
                {
                    hasNext = await enumerator.MoveNextAsync();
                }
                catch (Exception ex) when (!started && !cancellationToken.IsCancellationRequested)
                {
                    logger.LogWarning(ex, "LLM provider {Provider} failed before answering; trying the next one.", provider.Name);
                    failures.Add(ex);
                    break;
                }

                if (!hasNext)
                {
                    if (started)
                    {
                        yield break;
                    }

                    // An empty answer counts as a failure: let the next provider try.
                    failures.Add(new InvalidOperationException($"{provider.Name} returned an empty answer."));
                    break;
                }

                started = true;
                yield return enumerator.Current;
            }
        }

        throw new ChatUnavailableException(
            $"All LLM providers failed: {string.Join("; ", failures.Select(f => f.Message))}",
            failures);
    }
}
