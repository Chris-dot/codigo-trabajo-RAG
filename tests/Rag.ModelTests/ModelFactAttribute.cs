namespace Rag.ModelTests;

/// <summary>A fact that only runs when the model files and the reference embeddings are available.</summary>
public sealed class ModelFactAttribute : FactAttribute
{
    public ModelFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(EmbedderParityTests.ModelDirVariable))
            || string.IsNullOrEmpty(Environment.GetEnvironmentVariable(EmbedderParityTests.ReferenceVariable)))
        {
            Skip = $"Set {EmbedderParityTests.ModelDirVariable} and {EmbedderParityTests.ReferenceVariable} to run (see tools/embedding_reference.py).";
        }
    }
}
