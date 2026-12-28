namespace Rag.Core.Answering;

/// <summary>Events streamed to the client while an answer is produced, in this order.</summary>
public abstract record AnswerEvent;

/// <summary>The numbered chunks given to the model, sent before the answer starts.</summary>
public sealed record SourcesEvent(IReadOnlyList<AnswerSource> Sources) : AnswerEvent;

/// <summary>A piece of the answer text.</summary>
public sealed record TokenEvent(string Text) : AnswerEvent;

/// <summary>The sources the answer actually cited, in order of first citation.</summary>
public sealed record CitationsEvent(IReadOnlyList<AnswerSource> Citations) : AnswerEvent;

/// <summary>The answer is complete.</summary>
/// <param name="Provider">The LLM provider that answered (after any fallback).</param>
/// <param name="Refused">True when the model said the Código does not cover the question.</param>
public sealed record DoneEvent(string Provider, string PromptVersion, bool Refused, long RetrievalMs, long GenerationMs) : AnswerEvent;
