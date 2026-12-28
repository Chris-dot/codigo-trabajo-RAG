using Rag.Core.Answering;

namespace Rag.UnitTests.Answering;

public class CitationParserTests
{
    private static readonly AnswerSource[] Sources =
    [
        new(1, "67", "Art. 67", "", null, 47, 0.9),
        new(2, "68", "Art. 68", "", null, 48, 0.8),
        new(3, "70", "Art. 70", "", null, 49, 0.7),
    ];

    [Fact]
    public void Cited_sources_come_back_in_order_of_first_citation_each_once()
    {
        var cited = CitationParser.Parse("Son quince días [2]. Con más años, más días [1][2].", Sources);

        Assert.Equal([2, 1], cited.Select(c => c.Number));
    }

    [Fact]
    public void Comma_separated_markers_are_understood()
    {
        Assert.Equal([1, 3], CitationParser.Parse("Ver [1, 3].", Sources).Select(c => c.Number));
    }

    [Fact]
    public void Numbers_without_a_matching_source_are_ignored()
    {
        Assert.Equal([3], CitationParser.Parse("Inventado [9], real [3], año [2026].", Sources).Select(c => c.Number));
    }

    [Fact]
    public void An_answer_without_markers_cites_nothing()
    {
        Assert.Empty(CitationParser.Parse("No encontré esto en el Código del Trabajo.", Sources));
    }
}
