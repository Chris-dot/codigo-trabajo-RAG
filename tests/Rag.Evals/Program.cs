using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Rag.Core.Abstractions;
using Rag.Core.Evaluation;
using Rag.Infrastructure.Embeddings;
using Rag.Infrastructure.Persistence;
using Rag.Infrastructure.Retrieval;

// rag-evals validate               Check golden.json (no database needed).
// rag-evals run [options]          Score vector, keyword and hybrid retrieval against golden.json.
//
// Options for run:
//   --connection <cs>              Postgres connection string (default: $RAG_CONNECTION_STRING, else local Docker)
//   --model-dir <dir>              Embedding model folder (default: models/multilingual-e5-small)
//   --output <file>                JSON results (default: data/out/eval-results.json)
//   --min-recall-at-5 <0-1>        Fail (exit code 2) if the default method's Recall@5 is below this

const int CandidateDepth = 20;
int[] recallCutoffs = [1, 3, 5, 10];

var command = args.FirstOrDefault() ?? "validate";
var options = ParseOptions(args.Skip(1).ToArray());
if (options is null || command is not ("validate" or "run"))
{
    Console.Error.WriteLine("Usage: rag-evals validate | run [--connection <cs>] [--model-dir <dir>] [--output <file>] [--min-recall-at-5 <0-1>]");
    return 1;
}

var golden = LoadGolden();
if (golden is null)
{
    return 1;
}

Console.WriteLine($"Golden set: {golden.Count} questions ({golden.Count(g => g.Kind == "natural")} natural, {golden.Count(g => g.Kind == "reference")} reference).");
if (command == "validate")
{
    return 0;
}

var connectionString = options.GetValueOrDefault("--connection")
    ?? Environment.GetEnvironmentVariable("RAG_CONNECTION_STRING")
    ?? "Host=localhost;Port=5432;Database=rag;Username=rag;Password=rag";
var modelDirectory = options.GetValueOrDefault("--model-dir") ?? new E5EmbedderOptions().ModelDirectory;
var outputPath = options.GetValueOrDefault("--output") ?? Path.Combine("data", "out", "eval-results.json");

await using var dataSource = RagDataSource.Create(connectionString);
await using (var count = dataSource.CreateCommand("select count(*) from chunks where embedding is not null"))
{
    var chunks = (long)(await count.ExecuteScalarAsync())!;
    if (chunks == 0)
    {
        Console.Error.WriteLine("No embedded chunks in the database. Run `rag-ingest ingest` first.");
        return 1;
    }

    Console.WriteLine($"Corpus: {chunks} embedded chunks.");
}

using var embedder = new E5OnnxEmbedder(new E5EmbedderOptions { ModelDirectory = modelDirectory });

// Plain methods first, then hybrid variants. "default" is what the API uses (RetrievalOptions defaults).
var defaults = new RetrievalOptions();
var noLookup = defaults with { UseArticleLookup = false };
EvalConfig[] configs =
[
    new("vector", RetrievalMode.Vector, noLookup),
    new("keyword (BM25)", RetrievalMode.Keyword, noLookup),
    new("hybrid, keyword weight 1.0", RetrievalMode.Hybrid, noLookup with { KeywordWeight = 1.0 }),
    new("hybrid, keyword weight 0.5", RetrievalMode.Hybrid, noLookup with { KeywordWeight = 0.5 }),
    new("hybrid, keyword weight 0.25", RetrievalMode.Hybrid, noLookup with { KeywordWeight = 0.25 }),
    new($"hybrid, keyword weight {defaults.KeywordWeight:0.##} + article lookup (default)", RetrievalMode.Hybrid, defaults, IsDefault: true),
];

var results = new List<MethodResult>();
foreach (var config in configs)
{
    var retriever = new PostgresRetriever(dataSource, embedder, config.Options);
    var perQuestion = new List<QuestionResult>();
    foreach (var item in golden)
    {
        var retrieved = await retriever.RetrieveAsync(item.Question, CandidateDepth, config.Mode);
        var articles = RetrievalMetrics.UniqueInOrder(retrieved.Select(r => r.Chunk.Metadata.Articulo ?? "?"));
        var relevant = item.ExpectedArticles.ToHashSet(StringComparer.Ordinal);

        perQuestion.Add(new QuestionResult(
            item.Id,
            item.Kind,
            item.Question,
            item.ExpectedArticles,
            articles.Take(5).ToList(),
            recallCutoffs.ToDictionary(k => k, k => RetrievalMetrics.RecallAtK(articles, relevant, k)),
            RetrievalMetrics.ReciprocalRank(articles, relevant, maxRank: 10)));
    }

    results.Add(new MethodResult(
        config.Name,
        config.IsDefault,
        recallCutoffs.ToDictionary(k => k, k => perQuestion.Average(q => q.RecallAt[k])),
        perQuestion.Average(q => q.ReciprocalRank),
        perQuestion));
}

var report = BuildReport(results, golden.Count);
Console.WriteLine();
Console.WriteLine(report);

// In GitHub Actions, also show the table on the run's summary page.
if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is { Length: > 0 } summaryPath)
{
    await File.AppendAllTextAsync(summaryPath, report);
}

Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);
await File.WriteAllTextAsync(outputPath, JsonSerializer.Serialize(
    new { generatedAt = DateTimeOffset.UtcNow, questions = golden.Count, candidateDepth = CandidateDepth, methods = results },
    new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
Console.WriteLine($"Results written to {Path.GetFullPath(outputPath)}");

if (options.GetValueOrDefault("--min-recall-at-5") is { } threshold)
{
    var minimum = double.Parse(threshold, CultureInfo.InvariantCulture);
    var recall = results.Single(r => r.IsDefault).RecallAt[5];
    if (recall < minimum)
    {
        Console.Error.WriteLine($"Default retrieval Recall@5 {recall:F3} is below the required {minimum:F3}.");
        return 2;
    }

    Console.WriteLine($"Default retrieval Recall@5 {recall:F3} meets the required {minimum:F3}.");
}

return 0;

static string BuildReport(List<MethodResult> results, int questions)
{
    var report = new StringBuilder();
    report.AppendLine(CultureInfo.InvariantCulture, $"### Retrieval evaluation ({questions} questions)");
    report.AppendLine();
    report.AppendLine("| Method | Recall@1 | Recall@3 | Recall@5 | Recall@10 | MRR@10 | Recall@5 natural | Recall@5 reference |");
    report.AppendLine("|---|---|---|---|---|---|---|---|");
    foreach (var r in results)
    {
        var name = r.IsDefault ? $"**{r.Method}**" : r.Method;
        report.AppendLine(CultureInfo.InvariantCulture,
            $"| {name} | {r.RecallAt[1]:F3} | {r.RecallAt[3]:F3} | {r.RecallAt[5]:F3} | {r.RecallAt[10]:F3} | {r.Mrr:F3} | {ByKind(r, "natural"):F3} | {ByKind(r, "reference"):F3} |");
    }

    var chosen = results.Single(r => r.IsDefault);
    var misses = chosen.Questions.Where(q => q.RecallAt[5] < 1).ToList();
    report.AppendLine();
    report.AppendLine(CultureInfo.InvariantCulture, $"Questions the default method does not fully answer in the top 5: {misses.Count}");
    foreach (var miss in misses)
    {
        report.AppendLine(CultureInfo.InvariantCulture,
            $"- `{miss.Id}` {miss.Question} (expected Art. {string.Join(", ", miss.ExpectedArticles)}; got {string.Join(", ", miss.TopArticles)})");
    }

    report.AppendLine();
    return report.ToString();

    static double ByKind(MethodResult result, string kind)
    {
        var ofKind = result.Questions.Where(q => q.Kind == kind).ToList();
        return ofKind.Count == 0 ? 0 : ofKind.Average(q => q.RecallAt[5]);
    }
}

static List<GoldenItem>? LoadGolden()
{
    var path = Path.Combine(AppContext.BaseDirectory, "golden.json");
    var items = JsonSerializer.Deserialize<List<GoldenItem>>(File.ReadAllText(path), new JsonSerializerOptions(JsonSerializerDefaults.Web));
    if (items is null || items.Count == 0)
    {
        Console.Error.WriteLine("golden.json is empty or invalid.");
        return null;
    }

    var problems = items
        .Where(i => string.IsNullOrWhiteSpace(i.Id) || string.IsNullOrWhiteSpace(i.Question) || i.ExpectedArticles.Count == 0)
        .Select(i => $"'{i.Id}': missing id, question or expected articles")
        .Concat(items.GroupBy(i => i.Id).Where(g => g.Count() > 1).Select(g => $"duplicate id '{g.Key}'"))
        .Concat(items.Where(i => i.Kind is not ("natural" or "reference")).Select(i => $"'{i.Id}': kind must be natural or reference"))
        .ToList();

    if (problems.Count > 0)
    {
        problems.ForEach(p => Console.Error.WriteLine(p));
        return null;
    }

    return items;
}

static Dictionary<string, string>? ParseOptions(string[] args)
{
    if (args.Length % 2 != 0)
    {
        return null;
    }

    string[] known = ["--connection", "--model-dir", "--output", "--min-recall-at-5"];
    var options = new Dictionary<string, string>(StringComparer.Ordinal);
    for (var i = 0; i < args.Length; i += 2)
    {
        if (!known.Contains(args[i]))
        {
            return null;
        }

        options[args[i]] = args[i + 1];
    }

    return options;
}

internal sealed record GoldenItem(string Id, string Question, IReadOnlyList<string> ExpectedArticles, string Kind);

internal sealed record EvalConfig(string Name, RetrievalMode Mode, RetrievalOptions Options, bool IsDefault = false);

internal sealed record QuestionResult(
    string Id,
    string Kind,
    string Question,
    IReadOnlyList<string> ExpectedArticles,
    IReadOnlyList<string> TopArticles,
    Dictionary<int, double> RecallAt,
    double ReciprocalRank);

internal sealed record MethodResult(string Method, bool IsDefault, Dictionary<int, double> RecallAt, double Mrr, List<QuestionResult> Questions);
