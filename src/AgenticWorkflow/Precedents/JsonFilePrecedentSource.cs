using System.Text.Json;
using System.Text.Json.Serialization;

namespace AgenticWorkflow.Precedents;

// Loads precedents from a JSON file. Useful when a static catalog lives on disk rather than
// in code, or when the list needs to be updated without recompiling.
public sealed class JsonFilePrecedentSource : IPrecedentSource
{
    private readonly IReadOnlyList<Precedent> _catalog;

    public JsonFilePrecedentSource(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        using var stream = File.OpenRead(filePath);
        var entries = JsonSerializer.Deserialize<List<JsonPrecedentEntry>>(stream, JsonOptions)
            ?? throw new InvalidOperationException($"Could not deserialize precedents from '{filePath}'.");

        _catalog = entries.Select(e => new Precedent(e.Id, e.Summary)).ToList();
    }

    public Task<IReadOnlyList<Precedent>> FindAsync(string query, int top, CancellationToken ct = default)
    {
        var terms = query.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var ranked = _catalog
            .Select(p => (p, score: terms.Count(t => p.Summary.ToLowerInvariant().Contains(t))))
            .OrderByDescending(x => x.score)
            .Take(top)
            .Select(x => x.p)
            .ToList();
        return Task.FromResult<IReadOnlyList<Precedent>>(ranked);
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    // Internal DTO that keeps the public Precedent record free of serialization concerns.
    private sealed record JsonPrecedentEntry(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("summary")] string Summary);
}
