using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using Rag.Core.Abstractions;
using Rag.Core.Models;

namespace Rag.Core.Answering;

public sealed record AnswerOptions
{
    /// <summary>Chunks given to the model as context.</summary>
    public int ContextChunks { get; init; } = 6;

    public int MaxQuestionLength { get; init; } = 1000;

    /// <summary>Characters of each source shown as a preview.</summary>
    public int ExcerptLength { get; init; } = 280;
}

/// <summary>Retrieves context for a question and streams a cited answer.</summary>
public sealed class AnswerService(IRetriever retriever, IChatProvider chat, AnswerOptions? options = null)
{
    private readonly AnswerOptions _options = options ?? new AnswerOptions();

    public int MaxQuestionLength => _options.MaxQuestionLength;

    public async IAsyncEnumerable<AnswerEvent> AnswerAsync(
        string question,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(question);
        if (question.Length > _options.MaxQuestionLength)
        {
            throw new ArgumentException($"The question is longer than {_options.MaxQuestionLength} characters.", nameof(question));
        }

        var stopwatch = Stopwatch.StartNew();
        var retrieved = await retriever.RetrieveAsync(question, _options.ContextChunks, cancellationToken);
        var retrievalMs = stopwatch.ElapsedMilliseconds;

        var sources = retrieved.Select((r, i) => ToSource(r, i + 1)).ToList();
        yield return new SourcesEvent(sources);

        var messages = PromptBuilder.Build(question, sources, retrieved.Select(r => Body(r.Chunk.Content)).ToList());

        stopwatch.Restart();
        var answer = new StringBuilder();
        var provider = chat.Name;
        await foreach (var delta in chat.StreamAsync(messages, cancellationToken))
        {
            provider = delta.Provider;
            answer.Append(delta.Text);
            yield return new TokenEvent(delta.Text);
        }

        var text = answer.ToString();
        var refused = text.Contains(PromptBuilder.NotFoundAnswer.TrimEnd('.'), StringComparison.OrdinalIgnoreCase);
        yield return new CitationsEvent(refused ? [] : CitationParser.Parse(text, sources));
        yield return new DoneEvent(provider, PromptBuilder.PromptVersion, refused, retrievalMs, stopwatch.ElapsedMilliseconds);
    }

    private AnswerSource ToSource(RetrievedChunk retrieved, int number)
    {
        var content = retrieved.Chunk.Content;
        var newline = content.IndexOf('\n', StringComparison.Ordinal);
        var heading = newline < 0 ? content : content[..newline];
        var body = (newline < 0 ? content : content[(newline + 1)..]).Trim();
        var excerpt = body.Length <= _options.ExcerptLength ? body : body[.._options.ExcerptLength].TrimEnd() + "…";
        var metadata = retrieved.Chunk.Metadata;

        return new AnswerSource(number, metadata.Articulo, heading, excerpt, metadata.SourceUrl, metadata.Pagina, retrieved.Score);
    }

    /// <summary>The chunk text with its "Código del Trabajo, Art. ..." header kept: it tells the model which article it is.</summary>
    private static string Body(string content) => content.Trim();
}
