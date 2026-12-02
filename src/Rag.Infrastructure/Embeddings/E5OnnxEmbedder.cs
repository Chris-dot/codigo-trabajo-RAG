using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Rag.Core.Abstractions;

namespace Rag.Infrastructure.Embeddings;

/// <summary>
/// Runs intfloat/multilingual-e5-small in-process with ONNX Runtime (see ADR 0003).
/// e5 expects "query: " before questions and "passage: " before documents; this class adds them.
/// </summary>
public sealed class E5OnnxEmbedder : IEmbedder, IDisposable
{
    public const int EmbeddingDimensions = 384;

    private const string QueryPrefix = "query: ";
    private const string PassagePrefix = "passage: ";

    private readonly E5EmbedderOptions _options;
    private readonly XlmRobertaTokenizer _tokenizer;
    private readonly InferenceSession _session;
    private readonly bool _needsTokenTypeIds;
    private readonly string _outputName;

    public E5OnnxEmbedder(E5EmbedderOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        foreach (var path in new[] { options.ModelPath, options.TokenizerPath })
        {
            if (!File.Exists(path))
            {
                throw new FileNotFoundException(
                    $"Embedding model file not found: {Path.GetFullPath(path)}. " +
                    "Run scripts/download-model.ps1 (Windows) or scripts/download-model.sh first.",
                    path);
            }
        }

        _options = options;
        _tokenizer = new XlmRobertaTokenizer(options.TokenizerPath);

        using var sessionOptions = new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL };
        _session = new InferenceSession(options.ModelPath, sessionOptions);

        // The official export was made from a BERT-style graph and may also take token_type_ids.
        _needsTokenTypeIds = _session.InputMetadata.ContainsKey("token_type_ids");
        _outputName = _session.OutputMetadata.ContainsKey("last_hidden_state")
            ? "last_hidden_state"
            : _session.OutputMetadata.Keys.First();
    }

    public int Dimensions => EmbeddingDimensions;

    public async Task<float[]> EmbedQueryAsync(string query, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        var vectors = await EmbedAsync([QueryPrefix + query], cancellationToken);
        return vectors[0];
    }

    public Task<IReadOnlyList<float[]>> EmbedPassagesAsync(
        IReadOnlyList<string> passages,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(passages);
        return EmbedAsync(passages.Select(p => PassagePrefix + p).ToList(), cancellationToken);
    }

    /// <summary>Token ids exactly as fed to the model, for parity checks against Hugging Face.</summary>
    internal int[] Tokenize(string text) => _tokenizer.Encode(text, _options.MaxTokens);

    /// <summary>Embeds texts as-is, without the e5 prefixes.</summary>
    internal Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken)
    {
        // ONNX Runtime inference is CPU-bound and synchronous; keep it off the caller's thread.
        return Task.Run<IReadOnlyList<float[]>>(
            () =>
            {
                var results = new List<float[]>(texts.Count);
                for (var start = 0; start < texts.Count; start += _options.BatchSize)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var batch = texts.Skip(start).Take(_options.BatchSize).ToList();
                    results.AddRange(EmbedBatch(batch));
                }

                return results;
            },
            cancellationToken);
    }

    private List<float[]> EmbedBatch(List<string> texts)
    {
        var encoded = texts.Select(t => _tokenizer.Encode(t, _options.MaxTokens)).ToList();
        var batchSize = encoded.Count;
        var sequenceLength = encoded.Max(ids => ids.Length);

        var inputIds = new DenseTensor<long>([batchSize, sequenceLength]);
        var attentionMask = new DenseTensor<long>([batchSize, sequenceLength]);
        for (var b = 0; b < batchSize; b++)
        {
            for (var t = 0; t < sequenceLength; t++)
            {
                var isToken = t < encoded[b].Length;
                inputIds[b, t] = isToken ? encoded[b][t] : XlmRobertaTokenizer.PadId;
                attentionMask[b, t] = isToken ? 1 : 0;
            }
        }

        var inputs = new List<NamedOnnxValue>
        {
            NamedOnnxValue.CreateFromTensor("input_ids", inputIds),
            NamedOnnxValue.CreateFromTensor("attention_mask", attentionMask),
        };
        if (_needsTokenTypeIds)
        {
            inputs.Add(NamedOnnxValue.CreateFromTensor("token_type_ids", new DenseTensor<long>([batchSize, sequenceLength])));
        }

        using var outputs = _session.Run(inputs, new[] { _outputName });
        var hiddenTensor = outputs[0].AsTensor<float>();
        var hidden = hiddenTensor is DenseTensor<float> dense ? dense.Buffer.ToArray() : hiddenTensor.ToArray();
        var dimensions = hidden.Length / (batchSize * sequenceLength);
        var mask = attentionMask.Buffer.ToArray();

        var vectors = new List<float[]>(batchSize);
        for (var b = 0; b < batchSize; b++)
        {
            vectors.Add(EmbeddingMath.MeanPoolAndNormalize(
                hidden.AsSpan(b * sequenceLength * dimensions, sequenceLength * dimensions),
                mask.AsSpan(b * sequenceLength, sequenceLength),
                dimensions));
        }

        return vectors;
    }

    public void Dispose() => _session.Dispose();
}
