using Rag.Ingestion.Parsing;

namespace Rag.UnitTests.Ingestion;

public class ArticleParserTests
{
    private static IReadOnlyList<ParsedArticle> ParseSample() =>
        ArticleParser.Parse(BcnTextCleaner.Clean(BcnSample.Lines));

    [Fact]
    public void Finds_every_article_in_order()
    {
        var numbers = ParseSample().Select(a => a.Number);

        Assert.Equal(
            ["1", "2", "7", "18", "23 bis", "64 bis", "145-A", "152 quáter G", "152 quáter O bis", "159", "162", "1 transitorio", "2 transitorio"],
            numbers);
    }

    [Fact]
    public void Ignores_the_preamble_before_the_first_article()
    {
        Assert.DoesNotContain(ParseSample(), a => a.Text.Contains("Fíjase", StringComparison.Ordinal));
    }

    [Fact]
    public void Joins_lines_and_removes_furniture_from_article_text()
    {
        var article = ParseSample().Single(a => a.Number == "1");

        Assert.Equal(
            "Las relaciones laborales entre los empleadores y los trabajadores se regularán por este Código y por sus leyes complementarias.",
            article.Text);
    }

    [Fact]
    public void Rejoins_words_hyphenated_across_lines()
    {
        var article = ParseSample().Single(a => a.Number == "2");

        Assert.Contains("cumple el trabajo y la libertad", article.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Tracks_libro_titulo_and_capitulo()
    {
        var article = ParseSample().Single(a => a.Number == "7");

        Assert.Equal("LIBRO I - DEL CONTRATO INDIVIDUAL DE TRABAJO Y DE LA CAPACITACION LABORAL", article.Path.Libro);
        Assert.Equal("TITULO I - Del contrato individual de trabajo", article.Path.Titulo);
        Assert.Equal("CAPITULO I - NORMAS GENERALES", article.Path.Capitulo);
        Assert.Equal("Libro I, Título I, Capítulo I", article.Path.ToBreadcrumb());
        Assert.Equal(3, article.Page);
    }

    [Fact]
    public void Wrapped_cross_references_to_titulos_and_libros_are_not_headings()
    {
        var articles = ParseSample();

        Assert.Equal("Libro I, Título I, Capítulo I", articles.Single(a => a.Number == "23 bis").Path.ToBreadcrumb());
        Assert.Equal("Libro I, Título I, Capítulo I", articles.Single(a => a.Number == "145-A").Path.ToBreadcrumb());
        Assert.Contains("Título II del Libro I del presente Código.", articles.Single(a => a.Number == "7").Text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_new_titulo_resets_the_capitulo()
    {
        var article = ParseSample().Single(a => a.Number == "159");

        Assert.Equal("Libro I, Título V", article.Path.ToBreadcrumb());
        Assert.Null(article.Path.Capitulo);
    }

    [Fact]
    public void A_cross_reference_starting_a_line_does_not_start_a_new_article()
    {
        var article = ParseSample().Single(a => a.Number == "162");

        Assert.EndsWith("Art. 7°. del presente Código.", article.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Wrapped_lowercase_heading_words_are_not_headings()
    {
        SourceLine[] lines =
        [
            new(1, "Art. 10. Se aplicarán las normas del"),
            new(1, "título II de este libro."),
        ];

        var article = Assert.Single(ArticleParser.Parse(lines));
        Assert.Equal("Se aplicarán las normas del título II de este libro.", article.Text);
        Assert.Null(article.Path.Titulo);
    }

    [Theory]
    [InlineData("Art. 2 bis.- Texto.", "2 bis")]
    [InlineData("Artículo 152 quater G.- Texto.", "152 quáter G")]
    [InlineData("Art. 25º. Texto.", "25")]
    [InlineData("Artículo 3° transitorio.- Texto.", "3 transitorio")]
    [InlineData("Art. 7.o Texto.", "7")]
    [InlineData("Art. 1o Texto.", "1")]
    [InlineData("Art. 18 Texto.", "18")]
    [InlineData("Artículo 145-A.- Texto.", "145-A")]
    [InlineData("Art. 505-A.- Texto.", "505-A")]
    [InlineData("Art. 23 Bis. Texto.", "23 bis")]
    [InlineData("Artículo 152 quáter O bis.- Texto.", "152 quáter O bis")]
    public void Normalizes_article_numbers(string line, string expected)
    {
        var article = Assert.Single(ArticleParser.Parse([new SourceLine(1, line)]));

        Assert.Equal(expected, article.Number);
        Assert.Equal("Texto.", article.Text);
    }

    [Fact]
    public void Transitory_articles_get_their_own_section()
    {
        var articles = ParseSample();
        var first = articles.Single(a => a.Number == "1 transitorio");

        Assert.Equal("ARTICULOS TRANSITORIOS", first.Path.Libro);
        Assert.Null(first.Path.Titulo);
        Assert.Equal("Artículos transitorios", first.Path.ToBreadcrumb());
        Assert.Equal("Los trabajadores con contrato vigente.", articles.Single(a => a.Number == "2 transitorio").Text);
    }

    [Fact]
    public void Numbering_restarting_at_1_for_transitorios_does_not_merge_them_into_the_last_article()
    {
        var last = ParseSample().Single(a => a.Number == "162");

        Assert.DoesNotContain("disposiciones", last.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_line_after_the_header_word_without_capital_is_body_text()
    {
        SourceLine[] lines =
        [
            new(1, "Art. 30. Se entiende por jornada extraordinaria la que excede del máximo legal según el"),
            new(1, "Art. 22 del presente Código."),
        ];

        var article = Assert.Single(ArticleParser.Parse(lines));
        Assert.EndsWith("según el Art. 22 del presente Código.", article.Text, StringComparison.Ordinal);
    }
}
