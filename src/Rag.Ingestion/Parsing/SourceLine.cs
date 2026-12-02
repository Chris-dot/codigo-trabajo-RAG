namespace Rag.Ingestion.Parsing;

/// <summary>One line of text extracted from the source document, with the page it came from.</summary>
public sealed record SourceLine(int Page, string Text);
