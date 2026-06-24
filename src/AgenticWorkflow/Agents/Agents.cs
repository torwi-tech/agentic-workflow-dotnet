using Microsoft.Extensions.AI;

namespace AgenticWorkflow.Agents;

public sealed class ResearchAgent(IChatClient chat, IPrecedentSource precedents) : IAgent
{
    public const string SystemPrompt = "[RESEARCH] Você é um pesquisador jurídico. Resuma os precedentes relevantes para a tarefa, de forma objetiva.";
    public AgentRole Role => AgentRole.Research;

    public async Task<string> RunAsync(WorkflowState state, CancellationToken ct = default)
    {
        state.Precedents = await precedents.FindAsync(state.Task, top: 3, ct);
        var found = string.Join("\n", state.Precedents.Select(p => $"[{p.Id}] {p.Summary}"));

        var response = await chat.GetResponseAsync(
        [
            new(ChatRole.System, SystemPrompt),
            new(ChatRole.User, $"Tarefa: {state.Task}\nPrecedentes:\n{found}\nProduza as notas de pesquisa."),
        ], cancellationToken: ct);

        state.Research = response.Text?.Trim();
        return state.Research ?? string.Empty;
    }
}

public sealed class DraftAgent(IChatClient chat) : IAgent
{
    public const string SystemPrompt = "[DRAFT] Você redige peças jurídicas. Use SOMENTE a pesquisa fornecida e cite as fontes como [Fonte: id].";
    public AgentRole Role => AgentRole.Draft;

    public async Task<string> RunAsync(WorkflowState state, CancellationToken ct = default)
    {
        state.DraftAttempts++;
        var feedback = state.Review is { Approved: false } r
            ? "\nCorreções pedidas na revisão:\n- " + string.Join("\n- ", r.Issues)
            : string.Empty;

        var response = await chat.GetResponseAsync(
        [
            new(ChatRole.System, SystemPrompt),
            new(ChatRole.User, $"Tarefa: {state.Task}\nPesquisa:\n{state.Research}{feedback}\nRedija a peça."),
        ], cancellationToken: ct);

        state.Draft = response.Text?.Trim();
        return state.Draft ?? string.Empty;
    }
}

public sealed class ReviewAgent(IChatClient chat) : IAgent
{
    public const string SystemPrompt =
        "[REVIEW] Você revisa peças. Cheque coerência, contradições e citações. " +
        "Responda 'VEREDITO: APROVADO' ou 'VEREDITO: REVISAR' seguido das pendências em linhas com '- '.";
    public AgentRole Role => AgentRole.Review;

    public async Task<string> RunAsync(WorkflowState state, CancellationToken ct = default)
    {
        // Citation presence is a structural property of the review, not something we trust the model to enforce:
        // a draft with no [Fonte: id] is rejected before the model is even consulted. Whether the cited source
        // is the right one stays a review concern (the model's job).
        if (state.Draft is null || !state.Draft.Contains("[Fonte:", StringComparison.OrdinalIgnoreCase))
        {
            const string issue = "A minuta não cita nenhuma fonte ([Fonte: id]).";
            state.Review = ReviewVerdict.Reject([issue]);
            return $"VEREDITO: REVISAR\n- {issue}";
        }

        var response = await chat.GetResponseAsync(
        [
            new(ChatRole.System, SystemPrompt),
            new(ChatRole.User, $"Pesquisa:\n{state.Research}\n\nRascunho:\n{state.Draft}\n\nRevise."),
        ], cancellationToken: ct);

        var text = response.Text?.Trim() ?? string.Empty;
        state.Review = Parse(text);
        return text;
    }

    private static ReviewVerdict Parse(string text)
    {
        // Read verdict only from the VEREDITO: line; prose may mention "revisar" without it being the verdict.
        var verdictLine = text.Split('\n')
            .Select(l => l.Trim())
            .FirstOrDefault(l => l.StartsWith("VEREDITO:", StringComparison.OrdinalIgnoreCase));

        var approved = verdictLine is not null
            && verdictLine.Contains("APROVADO", StringComparison.OrdinalIgnoreCase)
            && !verdictLine.Contains("REVISAR", StringComparison.OrdinalIgnoreCase);

        if (approved) return ReviewVerdict.Ok();

        var issues = text.Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.StartsWith("- "))
            .Select(l => l[2..].Trim())
            .ToArray();
        return ReviewVerdict.Reject(issues.Length > 0 ? issues : ["Revisão solicitada sem detalhamento."]);
    }
}
