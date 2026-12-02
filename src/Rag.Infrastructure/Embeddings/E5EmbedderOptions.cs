namespace Rag.Infrastructure.Embeddings;

public sealed record E5EmbedderOptions
{
    public const string SectionName = "Embeddings";

    /// <summary>Folder with <c>model.onnx</c> and <c>sentencepiece.bpe.model</c> from intfloat/multilingual-e5-small.</summary>
    public string ModelDirectory { get; init; } = Path.Combine("models", "multilingual-e5-small");

    /// <summary>Sequence length limit of the model, special tokens included.</summary>
    public int MaxTokens { get; init; } = 512;

    /// <summary>Texts sent to the model in one forward pass.</summary>
    public int BatchSize { get; init; } = 16;

    public string ModelPath => Path.Combine(ModelDirectory, "model.onnx");

    public string TokenizerPath => Path.Combine(ModelDirectory, "sentencepiece.bpe.model");
}
