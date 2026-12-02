using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Rag.Ingestion.Parsing;

/// <summary>
/// Splits the cleaned text of the Código del Trabajo into articles, tracking
/// the Libro / Título / Capítulo / Párrafo each article belongs to.
/// Text before the first article (the decree's preamble) is ignored.
/// </summary>
public static partial class ArticleParser
{
    /// <summary>A heading's name can wrap; at most this many lines after the label are read as its name.</summary>
    private const int MaxHeadingNameLines = 3;

    private enum HeadingLevel
    {
        Libro,
        Titulo,
        Capitulo,
        Parrafo,
    }

    public static IReadOnlyList<ParsedArticle> Parse(IEnumerable<SourceLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var articles = new List<ParsedArticle>();
        var path = StructurePath.Root;

        // Current article being collected.
        string? number = null;
        int page = 0;
        var body = new StringBuilder();

        // Heading whose name is still being read (lines right after "LIBRO I").
        HeadingLevel? pendingHeading = null;
        string pendingLabel = string.Empty;
        var pendingName = new List<string>();

        // Guards against cross-references that happen to start a line ("Art. 162. ...").
        var lastPermanentNumber = 0;
        var lastTransitoryNumber = 0;

        // After "ARTICULOS TRANSITORIOS", numbering restarts at 1 and every article is transitory.
        var inTransitorySection = false;

        void FlushArticle()
        {
            if (number is not null)
            {
                articles.Add(new ParsedArticle(number, body.ToString().Trim(), path, page));
            }

            number = null;
            body.Clear();
        }

        void FlushHeading()
        {
            if (pendingHeading is not { } level)
            {
                return;
            }

            var heading = pendingName.Count == 0
                ? pendingLabel
                : $"{pendingLabel} - {string.Join(' ', pendingName)}";

            path = level switch
            {
                HeadingLevel.Libro => path.WithLibro(heading),
                HeadingLevel.Titulo => path.WithTitulo(heading),
                HeadingLevel.Capitulo => path.WithCapitulo(heading),
                _ => path.WithParrafo(heading),
            };

            pendingHeading = null;
            pendingName.Clear();
        }

        foreach (var line in lines)
        {
            var text = line.Text.Trim();
            if (text.Length == 0)
            {
                continue;
            }

            if (TryMatchHeading(text, out var level, out var label, out var isTransitorySection))
            {
                FlushArticle();
                FlushHeading();
                pendingHeading = level;
                pendingLabel = label;
                inTransitorySection |= isTransitorySection;
                continue;
            }

            if (TryMatchArticle(text, inTransitorySection, out var header)
                && IsPlausibleNext(header, lastPermanentNumber, lastTransitoryNumber))
            {
                FlushArticle();
                FlushHeading();

                if (header.Transitory)
                {
                    lastTransitoryNumber = header.BaseNumber;
                }
                else
                {
                    lastPermanentNumber = header.BaseNumber;
                }

                number = header.Id;
                page = line.Page;
                AppendLine(body, header.Rest);
                continue;
            }

            if (pendingHeading is not null)
            {
                if (pendingName.Count < MaxHeadingNameLines)
                {
                    pendingName.Add(text);
                }

                continue;
            }

            if (number is not null)
            {
                AppendLine(body, text);
            }
        }

        FlushArticle();
        return articles;
    }

    /// <summary>Appends a line, joining words hyphenated across a line break ("traba-" + "jador").</summary>
    private static void AppendLine(StringBuilder body, string text)
    {
        if (text.Length == 0)
        {
            return;
        }

        if (body.Length == 0)
        {
            body.Append(text);
            return;
        }

        var endsWithSplitWord = body.Length >= 2
            && body[^1] == '-'
            && char.IsLetter(body[^2])
            && char.IsLower(text[0]);

        if (endsWithSplitWord)
        {
            body.Length--;
            body.Append(text);
        }
        else
        {
            body.Append(' ').Append(text);
        }
    }

    /// <summary>
    /// Headings stand alone on their line ("LIBRO I", "Título I", "Capítulo VII", "Párrafo 1º");
    /// their name follows on the next lines. Requiring the whole line to be the label keeps
    /// wrapped cross-references like "Título II del Libro I del presente Código." out.
    /// </summary>
    private static bool TryMatchHeading(string text, out HeadingLevel level, out string label, out bool isTransitorySection)
    {
        level = default;
        label = string.Empty;
        isTransitorySection = false;

        if (!char.IsUpper(text[0]))
        {
            return false;
        }

        // "ARTICULOS TRANSITORIOS" / "DISPOSICIONES TRANSITORIAS" opens a section of its own, at Libro level.
        if (TransitorySection().IsMatch(text))
        {
            level = HeadingLevel.Libro;
            label = text.ToUpperInvariant();
            isTransitorySection = true;
            return true;
        }

        (Regex Pattern, HeadingLevel Level, string Kind)[] patterns =
        [
            (LibroHeading(), HeadingLevel.Libro, "LIBRO"),
            (TituloHeading(), HeadingLevel.Titulo, "TITULO"),
            (CapituloHeading(), HeadingLevel.Capitulo, "CAPITULO"),
            (ParrafoHeading(), HeadingLevel.Parrafo, "PARRAFO"),
        ];

        foreach (var (pattern, headingLevel, kind) in patterns)
        {
            var match = pattern.Match(text);
            if (!match.Success)
            {
                continue;
            }

            level = headingLevel;
            label = $"{kind} {match.Groups["n"].Value.ToUpperInvariant()}";
            return true;
        }

        return false;
    }

    private sealed record ArticleHeader(string Id, int BaseNumber, bool Transitory, string Rest);

    private static bool TryMatchArticle(string text, bool inTransitorySection, out ArticleHeader header)
    {
        header = null!;
        var match = ArticleHeading().Match(text);
        if (!match.Success)
        {
            return false;
        }

        var baseNumber = int.Parse(match.Groups["num"].Value, CultureInfo.InvariantCulture);
        var transitory = inTransitorySection || match.Groups["trans"].Success;

        // "145-A", "23 bis", "152 quáter G", "152 quáter O bis", "1 transitorio"
        var id = new StringBuilder().Append(baseNumber.ToString(CultureInfo.InvariantCulture));
        if (match.Groups["hletter"].Success)
        {
            id.Append('-').Append(match.Groups["hletter"].Value);
        }

        AppendPart(id, NormalizeSuffix(match.Groups["suffix"].Value));
        AppendPart(id, match.Groups["letter"].Value);
        AppendPart(id, NormalizeSuffix(match.Groups["suffix2"].Value));
        if (transitory)
        {
            id.Append(" transitorio");
        }

        header = new ArticleHeader(id.ToString(), baseNumber, transitory, match.Groups["rest"].Value.Trim());
        return true;
    }

    private static void AppendPart(StringBuilder id, string part)
    {
        if (part.Length > 0)
        {
            id.Append(' ').Append(part);
        }
    }

    private static string NormalizeSuffix(string suffix) =>
        suffix.ToLowerInvariant().Replace("quater", "quáter", StringComparison.Ordinal);

    /// <summary>
    /// Article numbers never go backwards within the permanent or the transitory articles,
    /// so a smaller number at the start of a line is a cross-reference, not a new article.
    /// </summary>
    private static bool IsPlausibleNext(ArticleHeader header, int lastPermanent, int lastTransitory) =>
        header.BaseNumber >= (header.Transitory ? lastTransitory : lastPermanent);

    [GeneratedRegex(@"^(ART[IÍ]CULOS|DISPOSICIONES)\s+TRANSITORI(OS|AS)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TransitorySection();

    [GeneratedRegex(@"^LIBRO\s+(?<n>[IVXL]+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LibroHeading();

    [GeneratedRegex(@"^T[IÍ]TULO\s+(?<n>PRELIMINAR|FINAL|[IVXL]+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TituloHeading();

    [GeneratedRegex(@"^CAP[IÍ]TULO\s+(?<n>[IVXL]+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CapituloHeading();

    [GeneratedRegex(@"^P[AÁ]RRAFO\s+(?:(?<n>\d+)\s*[°º]?|(?<n>[IVXL]+))$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ParrafoHeading();

    // Formats found in the BCN PDF:
    //   "Art. 1°.", "Art. 7.o Contrato", "Art. 1o Las", "Art. 159.-", "Art. 18 Otórgase" (no separator),
    //   "Artículo 145-A.-", "Art. 23 Bis.", "Artículo 152 quáter G.-", "Artículo 152 quáter O bis.-",
    //   "Artículo 1° transitorio.-"
    // The text after the header must start with a capital, digit or quote, so wrapped
    // cross-references ("Art. 22 del presente Código") are not taken as headers.
    [GeneratedRegex(
        @"^(?:Art\.|Art[ií]culo|ART[IÍ]CULO)\s*(?<num>\d+)"
        + @"(?:\s*\.\s*[oº°](?=[\s.\-–]|$)|\s*[oº°](?=[\s.\-–]|$))?"
        + @"(?:\s*-\s*(?<hletter>[A-ZÑ])(?=[\s.\-–]|$))?"
        + @"(?:\s+(?<suffix>(?i:bis|ter|qu[aá]ter|quinquies|sexies|septies|octies|nonies|decies)))?"
        + @"(?:\s+(?<letter>[A-ZÑ])(?=[\s.\-–]|$))?"
        + @"(?:\s+(?<suffix2>(?i:bis|ter|qu[aá]ter)))?"
        + @"(?:\s+(?<trans>transitorio))?"
        + @"\s*(?:\.\s*-|-|–|\.)?"
        + @"(?:\s+|$)(?<rest>(?:[A-ZÁÉÍÓÚÑ0-9""“(¿].*)?)$",
        RegexOptions.CultureInvariant)]
    private static partial Regex ArticleHeading();
}
