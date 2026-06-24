using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;

namespace AgenticWorkflow.Ai;

public sealed partial class CannedAgentChatClient : IChatClient
{
    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var list = messages.ToList();
        var system = list.FirstOrDefault(m => m.Role == ChatRole.System)?.Text ?? string.Empty;
        var user = list.LastOrDefault(m => m.Role == ChatRole.User)?.Text ?? string.Empty;

        var text = system switch
        {
            _ when system.Contains("[RESEARCH]") => Research(user),
            _ when system.Contains("[DRAFT]") => Draft(user),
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

    private static string Draft(string user)
    {
        var citations = Citation().Matches(user).Select(m => m.Value).Distinct().ToList();
        var cites = citations.Count > 0 ? " " + string.Join(' ', citations) : string.Empty;
        return $"MINUTA\n\nDiante do exposto e com fundamento na pesquisa, requer-se o provimento.{cites}";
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
