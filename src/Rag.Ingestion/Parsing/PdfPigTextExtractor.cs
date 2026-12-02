using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Rag.Ingestion.Parsing;

/// <summary>
/// Extracts text lines from a BCN (leychile.cl) PDF with PdfPig.
/// BCN prints amendment notes ("Ley 21643 Art. 1 N° 1 D.O. ...") in a right-hand margin column;
/// words starting to the right of <see cref="MarginNoteThreshold"/> × page width are dropped
/// so those notes don't get mixed into the article text.
/// </summary>
public sealed class PdfPigTextExtractor(double marginNoteThreshold = PdfPigTextExtractor.DefaultMarginNoteThreshold)
    : IPdfTextExtractor
{
    public const double DefaultMarginNoteThreshold = 0.72;

    /// <summary>Words whose baselines differ by less than this (in points) belong to the same line.</summary>
    private const double LineTolerance = 3.0;

    public double MarginNoteThreshold { get; } = marginNoteThreshold is > 0 and <= 1
        ? marginNoteThreshold
        : throw new ArgumentOutOfRangeException(nameof(marginNoteThreshold), "Must be in (0, 1].");

    /// <summary>Number of words dropped as margin notes by the last <see cref="Extract"/> call.</summary>
    public int DroppedMarginWords { get; private set; }

    public IReadOnlyList<SourceLine> Extract(string pdfPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pdfPath);

        var lines = new List<SourceLine>();
        DroppedMarginWords = 0;

        using var document = PdfDocument.Open(pdfPath);
        foreach (var page in document.GetPages())
        {
            var cutoff = page.Width * MarginNoteThreshold;
            var bodyWords = new List<Word>();

            foreach (var word in page.GetWords())
            {
                if (word.BoundingBox.Left >= cutoff)
                {
                    DroppedMarginWords++;
                    continue;
                }

                bodyWords.Add(word);
            }

            lines.AddRange(GroupIntoLines(bodyWords).Select(text => new SourceLine(page.Number, text)));
        }

        return lines;
    }

    private static IEnumerable<string> GroupIntoLines(List<Word> words)
    {
        // PDF coordinates start at the bottom of the page, so reading order is descending Y.
        var ordered = words
            .OrderByDescending(w => w.BoundingBox.Bottom)
            .ThenBy(w => w.BoundingBox.Left)
            .ToList();

        var current = new List<Word>();
        double? currentBottom = null;

        foreach (var word in ordered)
        {
            if (currentBottom is { } bottom && Math.Abs(word.BoundingBox.Bottom - bottom) > LineTolerance)
            {
                yield return JoinLine(current);
                current.Clear();
                currentBottom = null;
            }

            current.Add(word);
            currentBottom ??= word.BoundingBox.Bottom;
        }

        if (current.Count > 0)
        {
            yield return JoinLine(current);
        }
    }

    private static string JoinLine(List<Word> words) =>
        string.Join(' ', words.OrderBy(w => w.BoundingBox.Left).Select(w => w.Text));
}
