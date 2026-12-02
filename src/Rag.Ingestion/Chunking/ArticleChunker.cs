using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Rag.Core.Models;
using Rag.Ingestion.Parsing;

namespace Rag.Ingestion.Chunking;

/// <summary>
/// Turns articles into chunks: one chunk per article, and long articles split on
/// sentence boundaries with a small overlap. Every chunk starts with a context header
/// ("Código del Trabajo, Art. 159 (Libro I, Título V)") so both keyword search and
/// embeddings see which article the text belongs to.
/// </summary>
public static partial class ArticleChunker
{
    public static IReadOnlyList<ChunkDraft> Chunk(IEnumerable<ParsedArticle> articles, ChunkingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(articles);
        options ??= new ChunkingOptions();
        options.Validate();

        var chunks = new List<ChunkDraft>();
        foreach (var article in articles)
        {
            if (string.IsNullOrWhiteSpace(article.Text) || IsRepealed(article))
            {
                continue;
            }

            var bodies = SplitBody(article.Text, options);
            for (var part = 0; part < bodies.Count; part++)
            {
                var header = BuildHeader(article, part, bodies.Count);
                var content = $"{header}\n{bodies[part]}";
                var metadata = new ChunkMetadata(
                    article.Path.Libro,
                    article.Path.Titulo,
                    article.Path.Capitulo,
                    article.Path.Parrafo,
                    article.Number,
                    article.Page,
                    options.SourceUrl);

                chunks.Add(new ChunkDraft(chunks.Count, content, Sha256(content), metadata));
            }
        }

        return chunks;
    }

    /// <summary>Repealed articles ("Art. 64 Bis. DEROGADO") stay numbered in the code but have no content to retrieve.</summary>
    public static bool IsRepealed(ParsedArticle article) =>
        CountWords(article.Text) <= 3 && Repealed().IsMatch(article.Text);

    public static string Sha256(string content) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));

    private static string BuildHeader(ParsedArticle article, int part, int totalParts)
    {
        var header = new StringBuilder("Código del Trabajo, Art. ").Append(article.Number);

        var breadcrumb = article.Path.ToBreadcrumb();
        if (breadcrumb.Length > 0)
        {
            header.Append(" (").Append(breadcrumb).Append(')');
        }

        if (totalParts > 1)
        {
            header.Append(" [parte ").Append(part + 1).Append(" de ").Append(totalParts).Append(']');
        }

        return header.ToString();
    }

    private static List<string> SplitBody(string text, ChunkingOptions options)
    {
        var words = CountWords(text);
        if (words <= options.MaxWords)
        {
            return [text];
        }

        // Pieces no longer than MaxWords: sentences, with oversized sentences cut by word count.
        var pieces = new List<string>();
        foreach (var sentence in SentenceBoundary().Split(text))
        {
            var trimmed = sentence.Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }

            if (CountWords(trimmed) <= options.MaxWords - options.OverlapWords)
            {
                pieces.Add(trimmed);
            }
            else
            {
                pieces.AddRange(SplitByWords(trimmed, options.MaxWords - options.OverlapWords));
            }
        }

        var bodies = new List<string>();
        var current = new List<string>();
        var currentWords = 0;

        foreach (var piece in pieces)
        {
            var pieceWords = CountWords(piece);
            if (currentWords > 0 && currentWords + pieceWords > options.MaxWords)
            {
                var body = string.Join(' ', current);
                bodies.Add(body);

                var overlap = LastWords(body, options.OverlapWords);
                current.Clear();
                currentWords = 0;
                if (overlap.Length > 0)
                {
                    current.Add(overlap);
                    currentWords = CountWords(overlap);
                }
            }

            current.Add(piece);
            currentWords += pieceWords;
        }

        if (current.Count > 0)
        {
            bodies.Add(string.Join(' ', current));
        }

        return bodies;
    }

    private static IEnumerable<string> SplitByWords(string text, int maxWords)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < words.Length; i += maxWords)
        {
            yield return string.Join(' ', words.Skip(i).Take(maxWords));
        }
    }

    private static string LastWords(string text, int count)
    {
        if (count == 0)
        {
            return string.Empty;
        }

        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', words.Skip(Math.Max(0, words.Length - count)));
    }

    public static int CountWords(string text) =>
        text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

    [GeneratedRegex(@"^derogad[oa]\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Repealed();

    // Split after ". " or "; " when the next character starts a new sentence or list item.
    [GeneratedRegex(@"(?<=[.;:])\s+(?=[A-ZÁÉÍÓÚÑ0-9]|[a-z]\))", RegexOptions.CultureInvariant)]
    private static partial Regex SentenceBoundary();
}
