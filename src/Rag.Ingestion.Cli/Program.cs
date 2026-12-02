using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using Rag.Ingestion.Chunking;
using Rag.Ingestion.Parsing;

// rag-ingest chunk <pdf> [--out <file.jsonl>] [--margin <0-1>] [--max-words <n>] [--overlap <n>] [--dump-lines <file.txt>]
//
// Parses the BCN PDF of the Código del Trabajo into articles and chunks and writes them as JSON Lines,
// so the output can be inspected before anything is embedded or stored. (Embedding + Postgres: next step.)

if (args.Length < 2 || args[0] != "chunk")
{
    PrintUsage();
    return 1;
}

var pdfPath = args[1];
if (!File.Exists(pdfPath))
{
    Console.Error.WriteLine($"File not found: {pdfPath}");
    return 1;
}

var options = ParseOptions(args.Skip(2).ToArray());
if (options is null)
{
    PrintUsage();
    return 1;
}

var extractor = new PdfPigTextExtractor(options.Margin);
var rawLines = extractor.Extract(pdfPath);
var lines = BcnTextCleaner.Clean(rawLines);

if (options.DumpLinesPath is { } dumpPath)
{
    await File.WriteAllLinesAsync(dumpPath, lines.Select(l => $"[p{l.Page}] {l.Text}"));
    Console.WriteLine($"Cleaned lines written to {dumpPath}");
}

var articles = ArticleParser.Parse(lines);
var chunks = ArticleChunker.Chunk(articles, options.Chunking);

var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
{
    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // keep "á", "ñ" readable in the output file
};

Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(options.OutputPath))!);
await using (var writer = new StreamWriter(options.OutputPath))
{
    foreach (var chunk in chunks)
    {
        await writer.WriteLineAsync(JsonSerializer.Serialize(chunk, jsonOptions));
    }
}

var wordCounts = chunks.Select(c => ArticleChunker.CountWords(c.Content)).ToList();
var pages = rawLines.Count == 0 ? 0 : rawLines.Max(l => l.Page);

Console.WriteLine($"""

    Pages:               {pages}
    Lines (raw/cleaned): {rawLines.Count} / {lines.Count}
    Margin words dropped: {extractor.DroppedMarginWords}
    Articles:            {articles.Count} ({articles.Count(a => a.Number.EndsWith("transitorio", StringComparison.Ordinal))} transitory, {articles.Count(ArticleChunker.IsRepealed)} repealed and skipped)
    Chunks:              {chunks.Count}
    Words per chunk:     min {Stat(wordCounts.DefaultIfEmpty().Min())}, avg {Stat(wordCounts.DefaultIfEmpty().Average())}, max {Stat(wordCounts.DefaultIfEmpty().Max())}
    Output:              {Path.GetFullPath(options.OutputPath)}
    """);

PrintSpotChecks(articles);
return 0;

static string Stat(double value) => value.ToString("0", CultureInfo.InvariantCulture);

static void PrintSpotChecks(IReadOnlyList<ParsedArticle> articles)
{
    // Articles used in the golden set: quick visual check that numbering and structure look right.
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

static CliOptions? ParseOptions(string[] args)
{
    var result = new CliOptions();
    for (var i = 0; i < args.Length; i++)
    {
        if (i + 1 >= args.Length)
        {
            return null;
        }

        var value = args[++i];
        switch (args[i - 1])
        {
            case "--out":
                result = result with { OutputPath = value };
                break;
            case "--dump-lines":
                result = result with { DumpLinesPath = value };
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

static void PrintUsage() => Console.Error.WriteLine("""
    Usage:
      rag-ingest chunk <path-to-pdf> [options]

    Options:
      --out <file>         JSON Lines output (default: data/out/chunks.jsonl)
      --dump-lines <file>  Also write the cleaned text lines, for debugging the parser
      --margin <0-1>       Words starting right of this fraction of page width are margin notes (default: 0.72)
      --max-words <n>      Maximum words per chunk (default: 350)
      --overlap <n>        Words repeated between parts of a split article (default: 40)
    """);

internal sealed record CliOptions
{
    public string OutputPath { get; init; } = Path.Combine("data", "out", "chunks.jsonl");

    public string? DumpLinesPath { get; init; }

    public double Margin { get; init; } = PdfPigTextExtractor.DefaultMarginNoteThreshold;

    public ChunkingOptions Chunking { get; init; } = new();
}
