using Rag.Core.Retrieval;

namespace Rag.UnitTests.Retrieval;

public class ArticleReferenceTests
{
    [Theory]
    [InlineData("¿Qué establece el artículo 22 del Código del Trabajo?", "22")]
    [InlineData("¿Qué dice el art. 177 sobre el finiquito?", "177")]
    [InlineData("según el Art 161.", "161")]
    [InlineData("el artículo 1° del código", "1")]
    [InlineData("artículo N° 159", "159")]
    [InlineData("el artículo 152 quáter G regula el teletrabajo", "152 quáter G")]
    [InlineData("artículo 152 quater O bis", "152 quáter O bis")]
    [InlineData("¿qué dice el art 145-A?", "145-A")]
    [InlineData("artículo 2 bis", "2 bis")]
    [InlineData("el artículo 1 transitorio", "1 transitorio")]
    public void Finds_the_article_named_in_a_question(string question, string expected)
    {
        Assert.Equal([expected], ArticleReference.Parse(question));
    }

    [Fact]
    public void Finds_every_article_once_in_order()
    {
        Assert.Equal(["161", "162"], ArticleReference.Parse("Compara el artículo 161 con el art. 162 y el artículo 161."));
    }

    [Theory]
    [InlineData("¿Cuántos días de vacaciones me corresponden al año?")]
    [InlineData("Llevo 22 años trabajando en el arte")]
    [InlineData("el artículo 22 a los trabajadores")] // lowercase "a" is a word, not a letter suffix
    public void Ignores_numbers_that_are_not_article_references(string question)
    {
        var found = ArticleReference.Parse(question);

        Assert.DoesNotContain(found, id => id.EndsWith(" a", StringComparison.Ordinal) || id == "22 A");
        if (!question.Contains("artículo", StringComparison.Ordinal))
        {
            Assert.Empty(found);
        }
    }
}
