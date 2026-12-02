using Rag.Ingestion.Parsing;

namespace Rag.UnitTests.Ingestion;

public class BcnTextCleanerTests
{
    [Theory]
    [InlineData("DFL 1, TRABAJO (2002)")]
    [InlineData("Biblioteca del Congreso Nacional de Chile - www.leychile.cl - documento generado el 16-Feb-2024 página 1 de 308")]
    [InlineData("https://www.leychile.cl/")]
    public void Page_furniture_is_removed(string line)
    {
        Assert.True(BcnTextCleaner.IsPageFurniture(line));
    }

    [Theory]
    [InlineData("L. 19.759")]
    [InlineData("Ley 20940")]
    [InlineData("LEY 21643")]
    [InlineData("Art. 1 N° 1 D.O. 08.09.2016")]
    [InlineData("D.O. 18.03.2005")]
    [InlineData("NOTA")]
    public void Margin_notes_are_removed(string line)
    {
        Assert.True(BcnTextCleaner.IsMarginNote(line));
    }

    [Theory]
    [InlineData("Art. 159. El contrato de trabajo terminará en los siguientes casos:")]
    [InlineData("ley N° 19.728, sobre seguro de desempleo.")]
    [InlineData("Ley de presupuestos del sector público que corresponda.")]
    public void Body_text_is_kept(string line)
    {
        Assert.False(BcnTextCleaner.IsMarginNote(line));
        Assert.False(BcnTextCleaner.IsPageFurniture(line));
    }

    [Fact]
    public void Clean_collapses_whitespace_and_drops_blank_lines()
    {
        SourceLine[] lines = [new(1, "  Art. 1°.   Las   relaciones  "), new(1, "   ")];

        var cleaned = BcnTextCleaner.Clean(lines);

        var line = Assert.Single(cleaned);
        Assert.Equal("Art. 1°. Las relaciones", line.Text);
    }
}
