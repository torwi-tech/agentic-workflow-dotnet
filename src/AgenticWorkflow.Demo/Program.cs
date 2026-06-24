using AgenticWorkflow;
using AgenticWorkflow.Agents;
using AgenticWorkflow.Ai;
using AgenticWorkflow.HumanGate;
using AgenticWorkflow.Maf;
using AgenticWorkflow.Orchestration;
using AgenticWorkflow.Precedents;
using Microsoft.Extensions.DependencyInjection;

const string task = "Elaborar manifestação sobre prescrição intercorrente em execução fiscal";

Console.WriteLine("== Two approaches to approval / Duas abordagens de aprovação ==\n");

// -------------------------------------------------------------------------------------------------------
// Path 1: structural gate (composition-time, fail-fast). Keyless, so it always runs.
// -------------------------------------------------------------------------------------------------------
Console.WriteLine("Path 1 — structural gate (DI fail-fast), keyless");

// Forgetting the gate: AddAgenticWorkflow registers no IHumanGate, so resolving the Supervisor throws.
try
{
    using var sp = new ServiceCollection().AddAgenticWorkflow().BuildServiceProvider();
    sp.GetRequiredService<IWorkflowOrchestrator>();
    Console.WriteLine("  forgot the gate -> resolved (unexpected)");
}
catch (Exception ex)
{
    Console.WriteLine($"  forgot the gate -> throws at resolve ({ex.GetType().Name}) — cannot auto-approve");
}

// With a gate wired, the deliverable only reaches Emitted by passing through it.
{
    var chat = new CannedAgentChatClient();
    var precedents = new InMemoryPrecedentSource();
    var supervisor = new Supervisor(
        new ResearchAgent(chat, precedents), new DraftAgent(chat), new ReviewAgent(chat),
        new AutoApproveGate(), new WorkflowOptions());
    var result = await supervisor.RunAsync(task);
    Console.WriteLine($"  with gate (happy path) -> {result.Status}  ({string.Join(" -> ", result.TraceLines)})");
}

// Redraft path: first draft omits citations and is rejected; second draft adds them and is approved.
{
    var chat = new CannedRedraftChatClient();
    var precedents = new InMemoryPrecedentSource();
    var supervisor = new Supervisor(
        new ResearchAgent(chat, precedents), new DraftAgent(chat), new ReviewAgent(chat),
        new AutoApproveGate(), new WorkflowOptions { MaxDraftAttempts = 2 });
    var result = await supervisor.RunAsync(task);
    Console.WriteLine($"  with gate (redraft)    -> {result.Status}  ({string.Join(" -> ", result.TraceLines)})");
    Console.WriteLine($"    draft attempts: {result.Steps.Count(s => s.Phase == WorkflowPhase.Draft)}");
}

// Human-rejected path: review approves, but the human gate declines — workflow reaches RejectedByHuman, nothing is emitted.
{
    var chat = new CannedAgentChatClient();
    var precedents = new InMemoryPrecedentSource();
    var supervisor = new Supervisor(
        new ResearchAgent(chat, precedents), new DraftAgent(chat), new ReviewAgent(chat),
        new DelegateHumanGate(_ => false), new WorkflowOptions());
    var result = await supervisor.RunAsync(task);
    Console.WriteLine($"  with gate (rejected)   -> {result.Status}  ({string.Join(" -> ", result.TraceLines)})");
}

// -------------------------------------------------------------------------------------------------------
// Path 2: Microsoft Agent Framework opt-in, per-tool approval at runtime. Needs a real model.
// -------------------------------------------------------------------------------------------------------
Console.WriteLine("\nPath 2 — MAF ApprovalRequiredAIFunction (opt-in per tool), runtime");

var cfg = MafAzureConfig.TryLoad();
if (cfg is null)
{
    Console.WriteLine("  (no key — drop src/AgenticWorkflow.Demo/appsettings.secrets.local.json with the");
    Console.WriteLine("   AzureOpenAI block to run this path; see the README. Path 1 above needs no key.)");
}
else
{
    // Sensitive tool WRAPPED in ApprovalRequiredAIFunction, so the run pauses for approval.
    var wrapped = await MafApprovalDemo.RunAsync(cfg.Endpoint, cfg.Key, cfg.ChatDeployment,
        requireApprovalForEmit: true,
        approve: _ => { Console.WriteLine("  approval requested for the sensitive tool -> approving"); return true; });
    Console.WriteLine($"  wrapped (always_require) -> approvalRequested={wrapped.ApprovalWasRequested}");

    // Sensitive tool NOT wrapped, so it auto-invokes with no pause (the opt-in trade-off).
    var forgotten = await MafApprovalDemo.RunAsync(cfg.Endpoint, cfg.Key, cfg.ChatDeployment,
        requireApprovalForEmit: false, approve: _ => true);
    Console.WriteLine($"  forgotten (no wrap)      -> approvalRequested={forgotten.ApprovalWasRequested}  (emitted with no pause)");
}
