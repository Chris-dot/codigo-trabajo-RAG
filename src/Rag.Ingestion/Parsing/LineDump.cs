using System.Globalization;
using System.Text.RegularExpressions;

namespace Rag.Ingestion.Parsing;

/// <summary>
/// Plain-text form of extracted lines, one per row as "[p12] text". Written by
/// <c>rag-ingest chunk --dump-lines</c>; read back so the corpus can be rebuilt without the PDF
/// (the retrieval evaluation in CI uses a committed dump).
/// </summary>
public static partial class LineDump
{
    public static string Format(SourceLine line) =>
        string.Create(CultureInfo.InvariantCulture, $"[p{line.Page}] {line.Text}");

    public static IReadOnlyList<SourceLine> Read(IEnumerable<string> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var lines = new List<SourceLine>();
        var number = 0;
        foreach (var row in rows)
        {
            number++;
            if (string.IsNullOrWhiteSpace(row))
            {
                continue;
            }

            var match = Row().Match(row);
            if (!match.Success)
            {
                throw new FormatException($"Line {number} is not in the \"[p<page>] text\" format: {row}");
            }

            lines.Add(new SourceLine(int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), match.Groups[2].Value));
        }

        return lines;
    }

    [GeneratedRegex(@"^\[p(\d+)\] (.*)$")]
    private static partial Regex Row();
}
