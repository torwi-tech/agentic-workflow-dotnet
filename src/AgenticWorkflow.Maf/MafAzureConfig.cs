using System.Text.Json;

namespace AgenticWorkflow.Maf;

public sealed record AzureConfig(string Endpoint, string Key, string ChatDeployment);

// Loads Azure OpenAI configuration from a gitignored appsettings.secrets.local.json (the same convention as the
// lexrag-dotnet companion), searched from the app base directory upward so it works for both `dotnet run` and
// `dotnet test`. Returns null when the file is absent or still holds placeholders, which keeps the MAF demo and
// tests key-gated, so they run without a real model.
public static class MafAzureConfig
{
    public static AzureConfig? TryLoad()
    {
        foreach (var dir in CandidateDirectories())
        {
            var path = Path.Combine(dir, "appsettings.secrets.local.json");
            if (!File.Exists(path))
                continue;

            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (!doc.RootElement.TryGetProperty("AzureOpenAI", out var azure))
                continue;

            var endpoint = Read(azure, "Endpoint");
            var key = Read(azure, "Key");
            var deployment = Read(azure, "ChatDeployment") ?? "gpt-4.1-mini";

            if (IsReal(endpoint) && IsReal(key))
                return new AzureConfig(endpoint!, key!, deployment);
        }
        return null;
    }

    private static string? Read(JsonElement obj, string name)
        => obj.TryGetProperty(name, out var v) ? v.GetString() : null;

    // "Real" only if present and not an unfilled <placeholder>.
    private static bool IsReal(string? value)
        => !string.IsNullOrWhiteSpace(value) && !value.TrimStart().StartsWith('<');

    private static IEnumerable<string> CandidateDirectories()
    {
        var dir = AppContext.BaseDirectory;
        for (var i = 0; i < 8 && dir is not null; i++)
        {
            yield return dir;
            dir = Directory.GetParent(dir)?.FullName;
        }
    }
}
