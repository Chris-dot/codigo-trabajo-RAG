namespace Rag.Core.Answering;

/// <summary>A numbered context chunk shown to the model and, if cited, to the user.</summary>
/// <param name="Number">The n in the [n] markers.</param>
/// <param name="Heading">The chunk's first line, e.g. "Código del Trabajo, Art. 159 (Libro I, Título V)".</param>
/// <param name="Excerpt">The start of the chunk's text, for previews.</param>
public sealed record AnswerSource(
    int Number,
    string? Articulo,
    string Heading,
    string Excerpt,
    string? SourceUrl,
    int? Pagina,
    double Score);
