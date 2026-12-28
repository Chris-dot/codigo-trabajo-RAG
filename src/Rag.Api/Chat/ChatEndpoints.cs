using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Rag.Core.Abstractions;
using Rag.Core.Answering;

namespace Rag.Api.Chat;

public sealed record ChatRequest(string? Question);

public static class ChatEndpoints
{
    // Keep "Código" readable in the stream instead of "C\u00F3digo"; HTML-sensitive characters stay escaped.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    public static IEndpointRouteBuilder MapChatEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/chat", StreamAnswerAsync)
            .WithName("Chat")
            .WithSummary("Answers a question about the Código del Trabajo, streamed as server-sent events.")
            .WithDescription("Events, in order: sources, token (many), citations, done. On failure after the stream starts: error.")
            .Accepts<ChatRequest>("application/json")
            .Produces(StatusCodes.Status200OK, contentType: "text/event-stream")
            .ProducesValidationProblem();

        return app;
    }

    private static async Task StreamAnswerAsync(
        ChatRequest request,
        AnswerService answers,
        HttpContext context,
        ILogger<AnswerService> logger,
        CancellationToken cancellationToken)
    {
        var question = request.Question?.Trim();
        if (string.IsNullOrEmpty(question) || question.Length > answers.MaxQuestionLength)
        {
            var error = string.IsNullOrEmpty(question)
                ? "The question is required."
                : $"The question must be at most {answers.MaxQuestionLength} characters.";
            await Results.ValidationProblem(new Dictionary<string, string[]> { ["question"] = [error] }).ExecuteAsync(context);
            return;
        }

        var response = context.Response;
        response.ContentType = "text/event-stream; charset=utf-8";
        response.Headers.CacheControl = "no-cache";
        response.Headers["X-Accel-Buffering"] = "no"; // keep reverse proxies from buffering the stream

        try
        {
            await foreach (var answerEvent in answers.AnswerAsync(question, cancellationToken))
            {
                var (name, payload) = answerEvent switch
                {
                    SourcesEvent e => ("sources", (object)e.Sources),
                    TokenEvent e => ("token", new { text = e.Text }),
                    CitationsEvent e => ("citations", e.Citations),
                    DoneEvent e => ("done", e),
                    _ => throw new InvalidOperationException($"Unknown event {answerEvent.GetType().Name}."),
                };

                await WriteEventAsync(response, name, payload, cancellationToken);
            }
        }
        catch (ChatUnavailableException ex)
        {
            logger.LogError(ex, "No LLM provider could answer.");
            await WriteEventAsync(
                response,
                "error",
                new { code = "llm_unavailable", message = "El servicio de respuestas no está disponible en este momento. Inténtalo de nuevo en unos minutos." },
                CancellationToken.None);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The client went away; nothing to send.
        }
    }

    private static async Task WriteEventAsync(HttpResponse response, string name, object payload, CancellationToken cancellationToken)
    {
        // Server-sent events format: "event: <name>\ndata: <json>\n\n". JSON never contains a raw newline.
        await response.WriteAsync($"event: {name}\ndata: {JsonSerializer.Serialize(payload, Json)}\n\n", cancellationToken);
        await response.Body.FlushAsync(cancellationToken);
    }
}
