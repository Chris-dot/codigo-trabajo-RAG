using System.Globalization;
using System.Text.RegularExpressions;

namespace Rag.Core.Answering;

/// <summary>Maps the [n] markers in an answer back to the numbered sources.</summary>
public static partial class CitationParser
{
    /// <summary>
    /// Returns the cited sources in order of first citation, each once. Accepts "[1]", "[1][3]" and "[1, 3]";
    /// numbers that match no source (the model invented them) are ignored.
    /// </summary>
    public static IReadOnlyList<AnswerSource> Parse(string answer, IReadOnlyList<AnswerSource> sources)
    {
        ArgumentNullException.ThrowIfNull(answer);
        ArgumentNullException.ThrowIfNull(sources);

        var byNumber = sources.ToDictionary(s => s.Number);
        var cited = new List<AnswerSource>();
        foreach (Match match in Marker().Matches(answer))
        {
            foreach (var part in match.Groups[1].Value.Split(','))
            {
                if (int.TryParse(part.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                    && byNumber.TryGetValue(number, out var source)
                    && !cited.Contains(source))
                {
                    cited.Add(source);
                }
            }
        }

        return cited;
    }

    [GeneratedRegex(@"\[(\d{1,2}(?:\s*,\s*\d{1,2})*)\]")]
    private static partial Regex Marker();
}
