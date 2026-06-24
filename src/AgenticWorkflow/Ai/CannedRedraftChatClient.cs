using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;

namespace AgenticWorkflow.Ai;

// Deterministic client that triggers one redraft cycle: first draft omits citations (rejected),
// second draft includes them (approved). Useful for demo and integration tests without a live model.
public sealed partial class CannedRedraftChatClient : IChatClient
{
    private int _draftCalls;

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var list = messages.ToList();
        var system = list.FirstOrDefault(m => m.Role == ChatRole.System)?.Text ?? string.Empty;
        var user = list.LastOrDefault(m => m.Role == ChatRole.User)?.Text ?? string.Empty;

        var text = system switch
        {
            _ when system.Contains("[RESEARCH]") => Research(user),
            _ when system.Contains("[DRAFT]") => DraftWithRedraft(user),
            _ when system.Contains("[REVIEW]") => Review(user),
            _ => "(sem papel)",
        };
        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, text)));
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var response = await GetResponseAsync(messages, options, cancellationToken);
        yield return new ChatResponseUpdate(ChatRole.Assistant, response.Text);
    }

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;

    public void Dispose() { }

    private static string Research(string user)
    {
        var notes = PrecedentLine().Matches(user)
            .Select(m => $"- {m.Groups["sum"].Value.Trim()} [Fonte: {m.Groups["id"].Value.Trim()}]");
        var body = string.Join('\n', notes);
        return body.Length == 0
            ? "Notas de pesquisa: nenhum precedente relevante."
            : "Notas de pesquisa:\n" + body;
    }

    // First call omits citations so the supervisor rejects; second call adds them.
    private string DraftWithRedraft(string user)
    {
        _draftCalls++;
        if (_draftCalls == 1)
            return "MINUTA (rascunho inicial)\n\nDiante do exposto, requer-se o provimento. (citação pendente)";

        var citations = Citation().Matches(user).Select(m => m.Value).Distinct().ToList();
        var cites = citations.Count > 0 ? " " + string.Join(' ', citations) : " [Fonte: STJ-Tema-566]";
        return $"MINUTA (revisada)\n\nDiante do exposto e com fundamento na pesquisa, requer-se o provimento.{cites}";
    }

    private static string Review(string user)
    {
        var draftPart = user.Split("Rascunho:", 2, StringSplitOptions.None) is { Length: 2 } parts ? parts[1] : user;
        return Citation().IsMatch(draftPart)
            ? "VEREDITO: APROVADO"
            : "VEREDITO: REVISAR\n- incluir citações das fontes pesquisadas";
    }

    [GeneratedRegex(@"^\[(?<id>[^\]]+)\]\s*(?<sum>.+)$", RegexOptions.Multiline)]
    private static partial Regex PrecedentLine();

    [GeneratedRegex(@"\[Fonte:\s*[^\]]+\]")]
    private static partial Regex Citation();
}
