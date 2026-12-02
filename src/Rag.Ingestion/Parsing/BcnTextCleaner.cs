using System.Text.RegularExpressions;

namespace Rag.Ingestion.Parsing;

/// <summary>
/// Removes page furniture from BCN (leychile.cl) PDFs: the running header, the
/// "Biblioteca del Congreso Nacional..." footer, bare URLs, and amendment notes
/// that slipped past the margin filter.
/// </summary>
public static partial class BcnTextCleaner
{
    /// <summary>Amendment notes are short; longer lines are treated as body text.</summary>
    private const int MaxMarginNoteLength = 80;

    public static IReadOnlyList<SourceLine> Clean(IEnumerable<SourceLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var cleaned = new List<SourceLine>();
        foreach (var line in lines)
        {
            var text = Whitespace().Replace(line.Text, " ").Trim();
            if (text.Length == 0 || IsPageFurniture(text) || IsMarginNote(text))
            {
                continue;
            }

            cleaned.Add(line with { Text = text });
        }

        return cleaned;
    }

    public static bool IsPageFurniture(string text) =>
        RunningHeader().IsMatch(text)
        || text.StartsWith("Biblioteca del Congreso Nacional de Chile", StringComparison.OrdinalIgnoreCase)
        || PageCounter().IsMatch(text)
        || BareUrl().IsMatch(text);

    public static bool IsMarginNote(string text) =>
        text.Length <= MaxMarginNoteLength && MarginNote().IsMatch(text);

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    // "DFL 1, TRABAJO (2002)"
    [GeneratedRegex(@"^DFL\s*1\s*,\s*TRABAJO\s*\(\d{4}\)$", RegexOptions.IgnoreCase)]
    private static partial Regex RunningHeader();

    [GeneratedRegex(@"p[aá]gina\s+\d+\s+de\s+\d+$", RegexOptions.IgnoreCase)]
    private static partial Regex PageCounter();

    [GeneratedRegex(@"^https?://\S+$", RegexOptions.IgnoreCase)]
    private static partial Regex BareUrl();

    // "L. 19.759", "Ley 21643", "LEY 20940", "Art. 1 N° 1 D.O. 08.09.2016", "D.O. 18.03.2005", "NOTA", "NOTA 3"
    // Body text cites laws as "ley N° 19.728", which does not match.
    [GeneratedRegex(
        @"^(L\.\s?\d[\d.]*|LEY\s+\d+|Ley\s+\d{4,5}\b|D\.O\.\s*\d|DL\s+\d|NOTA(\s+\d+)?$|Art\.?\s+.*\bD\.O\.)",
        RegexOptions.CultureInvariant)]
    private static partial Regex MarginNote();
}
