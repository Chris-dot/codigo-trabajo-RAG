using System.Text.Json;

// Stage 2: this runner will score retrieval (Recall@5, MRR) for vector-only,
// keyword-only and hybrid search against golden.json, and fail CI below a threshold.
// For now it only validates and summarizes the golden set.

var path = Path.Combine(AppContext.BaseDirectory, "golden.json");
var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
var items = JsonSerializer.Deserialize<List<GoldenItem>>(File.ReadAllText(path), options)
    ?? throw new InvalidOperationException("golden.json is empty or invalid.");

var invalid = items.Where(i => string.IsNullOrWhiteSpace(i.Question) || i.ExpectedArticles.Count == 0).ToList();
if (invalid.Count > 0)
{
    Console.Error.WriteLine($"{invalid.Count} golden item(s) are missing a question or expected articles.");
    return 1;
}

Console.WriteLine($"Golden set: {items.Count} questions (target: ~30).");
foreach (var item in items)
{
    Console.WriteLine($"  - {item.Question} -> Art. {string.Join(", ", item.ExpectedArticles)}");
}

return 0;

internal sealed record GoldenItem(string Question, IReadOnlyList<string> ExpectedArticles);
