using Microsoft.ML.Tokenizers;

namespace Rag.Infrastructure.Embeddings;

/// <summary>
/// Reproduces Hugging Face's XLMRobertaTokenizer on top of the raw SentencePiece model.
/// XLM-R shifts every SentencePiece id by one and reserves the first ids for
/// &lt;s&gt;=0, &lt;pad&gt;=1, &lt;/s&gt;=2 and &lt;unk&gt;=3.
/// </summary>
internal sealed class XlmRobertaTokenizer
{
    public const int BosId = 0;
    public const int PadId = 1;
    public const int EosId = 2;
    public const int UnkId = 3;

    private const int FairseqOffset = 1;
    private const int SentencePieceUnkId = 0;

    private readonly SentencePieceTokenizer _sentencePiece;

    public XlmRobertaTokenizer(string sentencePieceModelPath)
    {
        using var stream = File.OpenRead(sentencePieceModelPath);
        // No BOS/EOS from SentencePiece: XLM-R adds its own <s> and </s>, with different ids (see Encode).
        _sentencePiece = SentencePieceTokenizer.Create(stream, false, false);
    }

    /// <summary>Encodes text as <c>&lt;s&gt; tokens &lt;/s&gt;</c>, truncated to <paramref name="maxTokens"/> ids in total.</summary>
    public int[] Encode(string text, int maxTokens)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxTokens, 3);

        var pieces = _sentencePiece.EncodeToIds(text);
        var bodyLength = Math.Min(pieces.Count, maxTokens - 2);

        var ids = new int[bodyLength + 2];
        ids[0] = BosId;
        for (var i = 0; i < bodyLength; i++)
        {
            ids[i + 1] = ToXlmRobertaId(pieces[i]);
        }

        ids[^1] = EosId;
        return ids;
    }

    internal static int ToXlmRobertaId(int sentencePieceId) =>
        sentencePieceId == SentencePieceUnkId ? UnkId : sentencePieceId + FairseqOffset;
}
