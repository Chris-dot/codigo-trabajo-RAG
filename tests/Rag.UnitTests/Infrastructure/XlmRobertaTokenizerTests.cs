using Rag.Infrastructure.Embeddings;

namespace Rag.UnitTests.Infrastructure;

public class XlmRobertaTokenizerTests
{
    [Theory]
    [InlineData(0, XlmRobertaTokenizer.UnkId)] // SentencePiece <unk> maps to XLM-R <unk>
    [InlineData(3, 4)]                          // every other piece is shifted by one
    [InlineData(250000, 250001)]
    public void SentencePiece_ids_are_shifted_like_Hugging_Face_does(int sentencePieceId, int expected)
    {
        Assert.Equal(expected, XlmRobertaTokenizer.ToXlmRobertaId(sentencePieceId));
    }
}
