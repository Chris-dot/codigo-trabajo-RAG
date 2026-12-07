using Rag.Ingestion.Parsing;

namespace Rag.UnitTests.Ingestion;

public class LineDumpTests
{
    [Fact]
    public void Lines_survive_a_round_trip()
    {
        SourceLine[] lines = [new(1, "Art. 1o Las relaciones laborales"), new(309, "[corchetes] y ñandú")];

        var read = LineDump.Read(lines.Select(LineDump.Format));

        Assert.Equal(lines, read);
    }

    [Fact]
    public void Blank_rows_are_skipped_and_malformed_rows_are_reported()
    {
        Assert.Single(LineDump.Read(["[p2] texto", "  "]));

        var error = Assert.Throws<FormatException>(() => LineDump.Read(["[p2] texto", "sin página"]));
        Assert.Contains("Line 2", error.Message, StringComparison.Ordinal);
    }
}
