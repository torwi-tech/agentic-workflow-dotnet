using System.ComponentModel;
using Azure;
using Azure.AI.OpenAI;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using OpenAI.Chat;
using ChatMessage = Microsoft.Extensions.AI.ChatMessage; // disambiguate from OpenAI.Chat.ChatMessage (imported for AsAIAgent)

namespace AgenticWorkflow.Maf;

public sealed record MafRunResult(string Text, bool ApprovalWasRequested, bool ToolWasInvoked);

// The Microsoft Agent Framework human-in-the-loop path, faithful to the GA API. The type names that compile
// against Microsoft.Agents.AI 1.10.0 on this path (an agent built with AsAIAgent) are ToolApprovalRequestContent
// / AsAIAgent / AgentSession; older tutorials show different names for the same flow.
// Ref: https://learn.microsoft.com/en-us/agent-framework/agents/tools/tool-approval
//
// Approval here is opt-in per tool, decided at runtime: a sensitive function wrapped in an
// ApprovalRequiredAIFunction makes the run pause and surface a ToolApprovalRequestContent for a human to
// approve or reject. A function that is not wrapped runs without a pause. The trade-off of opt-in is that
// forgetting to wrap a sensitive tool lets it auto-invoke. The AgenticWorkflow core uses a structural,
// composition-time gate instead (see docs/comparacao-gates.md).
public static class MafApprovalDemo
{
    // Runs the agent and drives the approval loop. When requireApprovalForEmit is true the sensitive "emit"
    // tool is wrapped and pauses for approval; when false it is left unwrapped and auto-invokes. `approve` is
    // the human decision for each request (true = approve).
    public static async Task<MafRunResult> RunAsync(
        string endpoint, string apiKey, string chatDeployment,
        bool requireApprovalForEmit,
        Func<ToolApprovalRequestContent, bool> approve, CancellationToken ct = default)
    {
        // Tools are local closures so each run owns its own invocation flag (no shared static state across runs).
        var emitWasCalled = false;

        [Description("Gather non-sensitive context for a legal task.")]
        string CollectContext([Description("The legal task")] string task)
            => $"Context gathered for: {task}";

        [Description("Emit the final legal pleading. Sensitive — must be approved before it runs.")]
        string EmitPleading([Description("The pleading body to emit")] string pleading)
        {
            emitWasCalled = true;
            return $"EMITTED: {pleading}";
        }

        // Selective approval: context-gathering always runs freely; only the sensitive emit may require approval.
        AIFunction collect = AIFunctionFactory.Create(CollectContext);
        AIFunction emitBase = AIFunctionFactory.Create(EmitPleading);
        AIFunction emit = requireApprovalForEmit ? new ApprovalRequiredAIFunction(emitBase) : emitBase;

        AIAgent agent = new AzureOpenAIClient(new Uri(endpoint), new AzureKeyCredential(apiKey))
            .GetChatClient(chatDeployment)
            .AsAIAgent(
                instructions: "Você produz peças jurídicas. Primeiro reúna o contexto, depois emita a peça.",
                tools: [collect, emit]);

        AgentSession session = await agent.CreateSessionAsync();
        AgentResponse response = await agent.RunAsync(
            "Produza e emita a manifestação sobre prescrição intercorrente em execução fiscal.",
            session, cancellationToken: ct);

        var approvalWasRequested = false;

        // Keep answering approval requests until the run completes without any.
        while (true)
        {
            var requests = response.Messages
                .SelectMany(m => m.Contents)
                .OfType<ToolApprovalRequestContent>()
                .ToList();
            if (requests.Count == 0)
                break;

            approvalWasRequested = true;
            var replies = requests
                .Select(r =>
                {
                    var ok = approve(r);
                    return new ChatMessage(ChatRole.User, [r.CreateResponse(ok, ok ? "approved" : "rejected by reviewer")]);
                })
                .ToList();
            response = await agent.RunAsync(replies, session, cancellationToken: ct);
        }

        return new MafRunResult(response.Text, approvalWasRequested, emitWasCalled);
    }
}
