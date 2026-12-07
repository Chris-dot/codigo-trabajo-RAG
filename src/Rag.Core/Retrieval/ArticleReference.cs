using System.Text;
using System.Text.RegularExpressions;

namespace Rag.Core.Retrieval;

/// <summary>
/// Finds explicit article references in a question ("artículo 22", "art. 161", "artículo 152 quáter G",
/// "art 145-A", "artículo 1 transitorio") and returns them in the same form as the chunk metadata.
/// A question that names an article should get that article first, whatever the search scores say.
/// </summary>
public static partial class ArticleReference
{
    public static IReadOnlyList<string> Parse(string question)
    {
        ArgumentNullException.ThrowIfNull(question);

        var ids = new List<string>();
        foreach (Match match in Reference().Matches(question))
        {
            var id = new StringBuilder(int.Parse(match.Groups["num"].Value, System.Globalization.CultureInfo.InvariantCulture)
                .ToString(System.Globalization.CultureInfo.InvariantCulture));

            if (match.Groups["hletter"].Success)
            {
                id.Append('-').Append(match.Groups["hletter"].Value.ToUpperInvariant());
            }

            if (match.Groups["suffix"].Success)
            {
                id.Append(' ').Append(match.Groups["suffix"].Value.ToLowerInvariant().Replace("quater", "quáter", StringComparison.Ordinal));
            }

            if (match.Groups["letter"].Success)
            {
                id.Append(' ').Append(match.Groups["letter"].Value);
            }

            if (match.Groups["suffix2"].Success)
            {
                id.Append(' ').Append(match.Groups["suffix2"].Value.ToLowerInvariant());
            }

            if (match.Groups["trans"].Success)
            {
                id.Append(" transitorio");
            }

            if (!ids.Contains(id.ToString()))
            {
                ids.Add(id.ToString());
            }
        }

        return ids;
    }

    // The trailing capital letter ("152 quáter G") is case-sensitive, so "artículo 22 a los..." is not read as "22 A".
    [GeneratedRegex(
        @"\bart(?:[íi]culo|\.)?\s*(?:n[°º.]?\s*)?(?<num>\d{1,3})[°º]?(?!\d)"
        + @"(?:\s*-\s*(?<hletter>[a-zñ])\b)?"
        + @"(?:\s+(?<suffix>bis|ter|qu[aá]ter|quinquies|sexies|septies|octies|nonies|decies)\b)?"
        + @"(?:\s+(?<letter>(?-i:[A-ZÑ]))\b)?"
        + @"(?:\s+(?<suffix2>bis|ter)\b)?"
        + @"(?:\s+(?<trans>transitorio)\b)?",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Reference();
}
