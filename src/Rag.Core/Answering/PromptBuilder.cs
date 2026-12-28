using System.Text;
using Rag.Core.Models;

namespace Rag.Core.Answering;

/// <summary>Builds the messages sent to the LLM: the versioned system prompt plus numbered context.</summary>
public static class PromptBuilder
{
    public const string PromptVersion = "answer.v1";

    /// <summary>The exact sentence the prompt asks for when the context has no answer.</summary>
    public const string NotFoundAnswer = "No encontré esto en el Código del Trabajo.";

    private static readonly Lazy<string> SystemPromptText = new(() => LoadPrompt(PromptVersion));

    public static string SystemPrompt => SystemPromptText.Value;

    public static IReadOnlyList<ChatMessage> Build(string question, IReadOnlyList<AnswerSource> sources, IReadOnlyList<string> contents)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(question);
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(contents);
        if (sources.Count != contents.Count)
        {
            throw new ArgumentException("Each source needs its content.", nameof(contents));
        }

        var user = new StringBuilder("Contexto:\n");
        for (var i = 0; i < sources.Count; i++)
        {
            user.Append('[').Append(sources[i].Number).Append("] ").Append(contents[i].Trim()).Append("\n\n");
        }

        user.Append("Pregunta: ").Append(question.Trim());

        return
        [
            new ChatMessage(ChatRole.System, SystemPrompt),
            new ChatMessage(ChatRole.User, user.ToString()),
        ];
    }

    private static string LoadPrompt(string version)
    {
        var assembly = typeof(PromptBuilder).Assembly;
        using var stream = assembly.GetManifestResourceStream($"Prompts.{version}.md")
            ?? throw new InvalidOperationException($"Prompt '{version}' is not embedded in {assembly.GetName().Name}.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Trim();
    }
}
