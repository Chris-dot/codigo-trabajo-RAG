using System.Text.Json;
using Rag.Infrastructure.Embeddings;

namespace Rag.ModelTests;

/// <summary>
/// The C# tokenizer and pooling must reproduce Hugging Face exactly; otherwise the stored
/// vectors would not match what the model was trained to produce, and retrieval quality
/// would silently drop. Reference values come from tools/embedding_reference.py.
/// </summary>
public sealed class EmbedderParityTests : IDisposable
{
    public const string ModelDirVariable = "RAG_MODEL_DIR";
    public const string ReferenceVariable = "RAG_EMBEDDING_REFERENCE";

    private const double MinimumCosineSimilarity = 0.9999;

    private readonly Lazy<E5OnnxEmbedder> _embedder = new(() => new E5OnnxEmbedder(new E5EmbedderOptions
    {
        ModelDirectory = Environment.GetEnvironmentVariable(ModelDirVariable)!,
    }));

    private static IReadOnlyList<ReferenceCase> LoadReference()
    {
        var path = Environment.GetEnvironmentVariable(ReferenceVariable)!;
        return JsonSerializer.Deserialize<List<ReferenceCase>>(
            File.ReadAllText(path),
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    [ModelFact]
    public void Token_ids_match_Hugging_Face()
    {
        var mismatches = new List<string>();
        foreach (var reference in LoadReference())
        {
            var ids = _embedder.Value.Tokenize(reference.Text);
            if (!ids.SequenceEqual(reference.InputIds))
            {
                var firstDifference = ids.Zip(reference.InputIds).TakeWhile(p => p.First == p.Second).Count();
                mismatches.Add(
                    $"'{Preview(reference.Text)}': {ids.Length} vs {reference.InputIds.Length} ids, first difference at position {firstDifference}");
            }
        }

        Assert.True(mismatches.Count == 0, "Token ids differ from Hugging Face:\n" + string.Join('\n', mismatches));
    }

    [ModelFact]
    public async Task Embeddings_match_Hugging_Face()
    {
        var references = LoadReference();
        var vectors = await _embedder.Value.EmbedAsync(references.Select(r => r.Text).ToList(), CancellationToken.None);

        for (var i = 0; i < references.Count; i++)
        {
            Assert.Equal(E5OnnxEmbedder.EmbeddingDimensions, vectors[i].Length);
            var similarity = EmbeddingMath.CosineSimilarity(vectors[i], references[i].Embedding);
            Assert.True(
                similarity >= MinimumCosineSimilarity,
                $"'{Preview(references[i].Text)}': cosine similarity {similarity:F6} < {MinimumCosineSimilarity}");
        }
    }

    [ModelFact]
    public async Task A_question_is_closest_to_the_article_that_answers_it()
    {
        var question = await _embedder.Value.EmbedQueryAsync("¿Cuántos días de vacaciones me corresponden al año?");
        var passages = await _embedder.Value.EmbedPassagesAsync(
        [
            "Código del Trabajo, Art. 67 (Libro I, Título I, Capítulo VII)\nLos trabajadores con más de un año de servicio tendrán derecho a un feriado anual de quince días hábiles, con remuneración íntegra.",
            "Código del Trabajo, Art. 159 (Libro I, Título V)\nEl contrato de trabajo terminará en los siguientes casos: 1.- Mutuo acuerdo de las partes. 2.- Renuncia del trabajador.",
        ]);

        var vacations = EmbeddingMath.CosineSimilarity(question, passages[0]);
        var termination = EmbeddingMath.CosineSimilarity(question, passages[1]);

        Assert.True(vacations > termination, $"Art. 67: {vacations:F4}, Art. 159: {termination:F4}");
    }

    private static string Preview(string text) => text.Length > 40 ? text[..40] + "…" : text;

    public void Dispose()
    {
        if (_embedder.IsValueCreated)
        {
            _embedder.Value.Dispose();
        }
    }

    private sealed record ReferenceCase(string Text, int[] InputIds, float[] Embedding);
}
