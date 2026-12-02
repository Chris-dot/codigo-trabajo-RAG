namespace Rag.Ingestion.Parsing;

/// <summary>One article of the code, with its full text and where it sits in the hierarchy.</summary>
/// <param name="Number">Normalized article id, e.g. "159", "152 quáter G", "1 transitorio".</param>
/// <param name="Text">Article body without its "Art. 159.-" header.</param>
/// <param name="Path">Libro / Título / Capítulo / Párrafo the article belongs to.</param>
/// <param name="Page">Page where the article starts.</param>
public sealed record ParsedArticle(string Number, string Text, StructurePath Path, int Page);
