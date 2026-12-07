using System.Diagnostics;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using Rag.Infrastructure.Embeddings;
using Rag.Infrastructure.Persistence;
using Rag.Ingestion;
using Rag.Ingestion.Chunking;
using Rag.Ingestion.Parsing;

// rag-ingest chunk   <source> [options]   Parse and chunk; write JSON Lines for inspection.
// rag-ingest migrate           [options]   Apply pending database migrations.
// rag-ingest ingest  <source> [options]   Migrate, parse, chunk, embed and store. Unchanged chunks are skipped.
//
// <source> is the BCN PDF, or a .txt line dump written by --dump-lines (used by the CI evaluation).

const string DocumentTitle = "Código del Trabajo (DFL 1, 2002)";

if (args.Length == 0 || CliOptions.Parse(args.Skip(1).ToArray()) is not { } options)
{
    PrintUsage();
    return 1;
}

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancellation.Cancel();
};

try
{
    return args[0] switch
    {
        "chunk" => await ChunkAsync(options),
        "migrate" => await MigrateAsync(options, cancellation.Token),
        "ingest" => await IngestAsync(options, cancellation.Token),
        _ => Usage(),
    };
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("Cancelled.");
    return 130;
}

static async Task<int> ChunkAsync(CliOptions options)
{
    if (ParsePdf(options) is not { } parsed)
    {
        return 1;
    }

    var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // keep "á", "ñ" readable in the output file
    };

    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(options.OutputPath))!);
    await using (var writer = new StreamWriter(options.OutputPath))
    {
        foreach (var chunk in parsed.Chunks)
        {
            await writer.WriteLineAsync(JsonSerializer.Serialize(chunk, jsonOptions));
        }
    }

    Console.WriteLine($"Output:              {Path.GetFullPath(options.OutputPath)}");
    PrintSpotChecks(parsed.Articles);
    return 0;
}

static async Task<int> MigrateAsync(CliOptions options, CancellationToken cancellationToken)
{
    await using var dataSource = RagDataSource.Create(options.ConnectionString);
    var applied = await new DatabaseMigrator(dataSource).MigrateAsync(cancellationToken);
    Console.WriteLine(applied.Count == 0
        ? "Database is up to date."
        : $"Applied migrations: {string.Join(", ", applied)}");
    return 0;
}

static async Task<int> IngestAsync(CliOptions options, CancellationToken cancellationToken)
{
    if (await MigrateAsync(options, cancellationToken) != 0 || ParsePdf(options) is not { } parsed)
    {
        return 1;
    }

    Console.WriteLine($"Loading embedding model from {Path.GetFullPath(options.ModelDirectory)} ...");
    using var embedder = new E5OnnxEmbedder(new E5EmbedderOptions { ModelDirectory = options.ModelDirectory });
    await using var dataSource = RagDataSource.Create(options.ConnectionString);
    var service = new IngestionService(embedder, new PostgresChunkStore(dataSource));

    var stopwatch = Stopwatch.StartNew();
    var lastReport = TimeSpan.Zero;
    var progress = new Progress<int>(done =>
    {
        if (stopwatch.Elapsed - lastReport < TimeSpan.FromSeconds(5))
        {
            return;
        }

        lastReport = stopwatch.Elapsed;
        Console.WriteLine($"  embedded {done} chunks ({stopwatch.Elapsed:mm\\:ss})");
    });

    var result = await service.IngestAsync(
        DocumentTitle,
        options.Chunking.SourceUrl ?? options.SourceUrlFallback,
        parsed.Chunks,
        progress,
        cancellationToken: cancellationToken);

    Console.WriteLine($"""

        Document:   {result.DocumentId}
        Chunks:     {result.TotalChunks}
        Embedded:   {result.Embedded}
        Unchanged:  {result.Unchanged} (skipped, same content hash)
        Deleted:    {result.Deleted} (beyond the end of the document)
        Time:       {stopwatch.Elapsed:mm\:ss}
        """);
    return 0;
}

static ParsedPdf? ParsePdf(CliOptions options)
{
    if (options.PdfPath is not { } sourcePath || !File.Exists(sourcePath))
    {
        Console.Error.WriteLine($"Source not found: {options.PdfPath ?? "(none given)"}. See data/README.md.");
        return null;
    }

    IReadOnlyList<SourceLine> rawLines;
    var droppedMarginWords = 0;
    if (sourcePath.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
    {
        // A line dump is already extracted; cleaning again is harmless and keeps one code path.
        rawLines = LineDump.Read(File.ReadLines(sourcePath));
    }
    else
    {
        var extractor = new PdfPigTextExtractor(options.Margin);
        rawLines = extractor.Extract(sourcePath);
        droppedMarginWords = extractor.DroppedMarginWords;
    }

    var lines = BcnTextCleaner.Clean(rawLines);

    if (options.DumpLinesPath is { } dumpPath)
    {
        File.WriteAllLines(dumpPath, lines.Select(LineDump.Format));
        Console.WriteLine($"Cleaned lines written to {dumpPath}");
    }

    var articles = ArticleParser.Parse(lines);
    var chunks = ArticleChunker.Chunk(articles, options.Chunking);

    var wordCounts = chunks.Select(c => ArticleChunker.CountWords(c.Content)).ToList();
    var pages = rawLines.Count == 0 ? 0 : rawLines.Max(l => l.Page);
    Console.WriteLine($"""

        Pages:               {pages}
        Lines (raw/cleaned): {rawLines.Count} / {lines.Count}
        Margin words dropped: {droppedMarginWords}
        Articles:            {articles.Count} ({articles.Count(a => a.Number.EndsWith("transitorio", StringComparison.Ordinal))} transitory, {articles.Count(ArticleChunker.IsRepealed)} repealed and skipped)
        Chunks:              {chunks.Count}
        Words per chunk:     min {Stat(wordCounts.DefaultIfEmpty().Min())}, avg {Stat(wordCounts.DefaultIfEmpty().Average())}, max {Stat(wordCounts.DefaultIfEmpty().Max())}
        """);

    return new ParsedPdf(articles, chunks);
}

static string Stat(double value) => value.ToString("0", CultureInfo.InvariantCulture);

static void PrintSpotChecks(IReadOnlyList<ParsedArticle> articles)
{
    // Articles used in the golden set and formats that were hard to parse.
    string[] spotChecks = ["1", "22", "67", "145-A", "152 quáter O bis", "159", "161", "1 transitorio"];
    Console.WriteLine("Spot checks:");
    foreach (var number in spotChecks)
    {
        var article = articles.FirstOrDefault(a => a.Number == number);
        if (article is null)
        {
            Console.WriteLine($"  Art. {number}: NOT FOUND");
            continue;
        }

        var preview = article.Text.Length > 90 ? article.Text[..90] + "…" : article.Text;
        Console.WriteLine($"  Art. {number} (p. {article.Page}, {article.Path.ToBreadcrumb()}): {preview}");
    }
}

static int Usage()
{
    PrintUsage();
    return 1;
}

static void PrintUsage() => Console.Error.WriteLine("""
    Usage:
      rag-ingest chunk   <source> [options]   Parse and chunk; write JSON Lines for inspection
      rag-ingest migrate          [options]   Apply pending database migrations
      rag-ingest ingest  <source> [options]   Migrate, parse, chunk, embed and store

    <source> is the BCN PDF, or a .txt line dump written by --dump-lines.

    Options:
      --out <file>          JSON Lines output for 'chunk' (default: data/out/chunks.jsonl)
      --dump-lines <file>   Also write the cleaned text lines, for debugging the parser
      --margin <0-1>        Words starting right of this fraction of page width are margin notes (default: 0.72)
      --max-words <n>       Maximum words per chunk (default: 350)
      --overlap <n>         Words repeated between parts of a split article (default: 40)
      --connection <cs>     Postgres connection string
                            (default: $RAG_CONNECTION_STRING, else the local Docker database)
      --model-dir <dir>     Folder with model.onnx and sentencepiece.bpe.model
                            (default: models/multilingual-e5-small; see scripts/download-model.*)
    """);

internal sealed record ParsedPdf(IReadOnlyList<ParsedArticle> Articles, IReadOnlyList<ChunkDraft> Chunks);

internal sealed record CliOptions
{
    private const string LocalDockerConnection = "Host=localhost;Port=5432;Database=rag;Username=rag;Password=rag";

    public string? PdfPath { get; init; }

    public string OutputPath { get; init; } = Path.Combine("data", "out", "chunks.jsonl");

    public string? DumpLinesPath { get; init; }

    public double Margin { get; init; } = PdfPigTextExtractor.DefaultMarginNoteThreshold;

    public ChunkingOptions Chunking { get; init; } = new();

    public string SourceUrlFallback => new ChunkingOptions().SourceUrl!;

    public string ConnectionString { get; init; } =
        Environment.GetEnvironmentVariable("RAG_CONNECTION_STRING") ?? LocalDockerConnection;

    public string ModelDirectory { get; init; } = new E5EmbedderOptions().ModelDirectory;

    /// <summary>Parses "[pdf] [--option value]...". Returns null on unknown or malformed options.</summary>
    public static CliOptions? Parse(string[] args)
    {
        var result = new CliOptions();
        var i = 0;

        if (i < args.Length && !args[i].StartsWith("--", StringComparison.Ordinal))
        {
            result = result with { PdfPath = args[i++] };
        }

        for (; i < args.Length; i += 2)
        {
            if (i + 1 >= args.Length)
            {
                return null;
            }

            var value = args[i + 1];
            switch (args[i])
            {
                case "--out":
                    result = result with { OutputPath = value };
                    break;
                case "--dump-lines":
                    result = result with { DumpLinesPath = value };
                    break;
                case "--connection":
                    result = result with { ConnectionString = value };
                    break;
                case "--model-dir":
                    result = result with { ModelDirectory = value };
                    break;
                case "--margin" when double.TryParse(value, CultureInfo.InvariantCulture, out var margin):
                    result = result with { Margin = margin };
                    break;
                case "--max-words" when int.TryParse(value, CultureInfo.InvariantCulture, out var maxWords):
                    result = result with { Chunking = result.Chunking with { MaxWords = maxWords } };
                    break;
                case "--overlap" when int.TryParse(value, CultureInfo.InvariantCulture, out var overlap):
                    result = result with { Chunking = result.Chunking with { OverlapWords = overlap } };
                    break;
                default:
                    return null;
            }
        }

        return result;
    }
}
