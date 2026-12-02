using Rag.Ingestion.Chunking;
using Rag.Ingestion.Parsing;

namespace Rag.UnitTests.Ingestion;

public class ArticleChunkerTests
{
    private static readonly StructurePath LibroITituloV = StructurePath.Root
        .WithLibro("LIBRO I - DEL CONTRATO INDIVIDUAL")
        .WithTitulo("TITULO V - DE LA TERMINACION DEL CONTRATO");

    [Fact]
    public void A_short_article_becomes_one_chunk_with_a_context_header()
    {
        var article = new ParsedArticle("159", "El contrato de trabajo terminará en los siguientes casos.", LibroITituloV, 120);

        var chunk = Assert.Single(ArticleChunker.Chunk([article]));

        Assert.Equal(
            "Código del Trabajo, Art. 159 (Libro I, Título V)\nEl contrato de trabajo terminará en los siguientes casos.",
            chunk.Content);
        Assert.Equal("159", chunk.Metadata.Articulo);
        Assert.Equal(120, chunk.Metadata.Pagina);
        Assert.Equal("LIBRO I - DEL CONTRATO INDIVIDUAL", chunk.Metadata.Libro);
        Assert.Equal("https://www.bcn.cl/leychile/navegar?idNorma=207436", chunk.Metadata.SourceUrl);
    }

    [Fact]
    public void A_long_article_is_split_on_sentences_within_the_word_limit()
    {
        var sentences = Enumerable.Range(1, 30).Select(i => $"Oración número {i} con algunas palabras adicionales de relleno.");
        var article = new ParsedArticle("161", string.Join(' ', sentences), LibroITituloV, 1);
        var options = new ChunkingOptions { MaxWords = 60, OverlapWords = 10 };

        var chunks = ArticleChunker.Chunk([article], options);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c =>
        {
            var body = c.Content.Split('\n', 2)[1];
            Assert.True(ArticleChunker.CountWords(body) <= options.MaxWords);
        });
        Assert.Contains($"[parte 1 de {chunks.Count}]", chunks[0].Content, StringComparison.Ordinal);
        Assert.Contains("Oración número 30", chunks[^1].Content, StringComparison.Ordinal);
    }

    [Fact]
    public void Consecutive_parts_overlap()
    {
        var sentences = Enumerable.Range(1, 30).Select(i => $"Oración número {i} con algunas palabras adicionales de relleno.");
        var article = new ParsedArticle("161", string.Join(' ', sentences), LibroITituloV, 1);

        var chunks = ArticleChunker.Chunk([article], new ChunkingOptions { MaxWords = 60, OverlapWords = 10 });

        var firstBody = chunks[0].Content.Split('\n', 2)[1];
        var secondBody = chunks[1].Content.Split('\n', 2)[1];
        var tail = string.Join(' ', firstBody.Split(' ').TakeLast(10));
        Assert.StartsWith(tail, secondBody, StringComparison.Ordinal);
    }

    [Fact]
    public void Indexes_are_sequential_and_hashes_are_stable()
    {
        ParsedArticle[] articles =
        [
            new("1", "Primer artículo.", StructurePath.Root, 1),
            new("2", "Segundo artículo.", StructurePath.Root, 1),
        ];

        var first = ArticleChunker.Chunk(articles);
        var second = ArticleChunker.Chunk(articles);

        Assert.Equal([0, 1], first.Select(c => c.Index));
        Assert.Equal(first.Select(c => c.ContentHash), second.Select(c => c.ContentHash));
        Assert.Equal(64, first[0].ContentHash.Length);
        Assert.NotEqual(first[0].ContentHash, first[1].ContentHash);
    }

    [Fact]
    public void Empty_articles_are_skipped()
    {
        var chunks = ArticleChunker.Chunk([new ParsedArticle("3", "  ", StructurePath.Root, 1)]);

        Assert.Empty(chunks);
    }

    [Fact]
    public void Overlap_must_be_smaller_than_half_the_chunk()
    {
        var options = new ChunkingOptions { MaxWords = 100, OverlapWords = 60 };

        Assert.Throws<ArgumentOutOfRangeException>(() => ArticleChunker.Chunk([], options));
    }

    [Theory]
    [InlineData("DEROGADO")]
    [InlineData("Derogado.")]
    public void Repealed_articles_are_skipped(string text)
    {
        var chunks = ArticleChunker.Chunk([new ParsedArticle("64 bis", text, StructurePath.Root, 45)]);

        Assert.Empty(chunks);
    }
}
