using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Rag.Api.Chat;
using Rag.Api.Health;
using Rag.Core.Abstractions;
using Rag.Core.Answering;
using Rag.Infrastructure;
using Rag.Infrastructure.Health;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddRagInfrastructure(builder.Configuration, builder.Environment.ContentRootPath);
builder.Services.AddSingleton(new AnswerOptions());
builder.Services.AddSingleton(sp => new AnswerService(
    sp.GetRequiredService<IRetriever>(),
    sp.GetRequiredService<IChatProvider>(),
    sp.GetRequiredService<AnswerOptions>()));

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Liveness: the process is up. Checks no dependencies, so it stays cheap.
app.MapHealthChecks("/health", new HealthCheckOptions
{
    Predicate = _ => false,
});

app.MapChatEndpoints();

// Readiness: Postgres and pgvector are reachable, and which LLM providers are configured.
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains(HealthTags.Ready),
    ResponseWriter = HealthResponseWriter.WriteJsonAsync,
});

app.Run();

// Lets WebApplicationFactory<Program> find the entry point in integration tests.
public partial class Program;
