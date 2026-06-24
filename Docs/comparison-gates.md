# Two approaches to approval

**English** · [Português](comparacao-gates.md)

When an agent produces a business deliverable (here a legal pleading), the question is how to guarantee a person approves before anything is emitted. This repository implements that guarantee two ways and compares them honestly. Both are real and tested; neither is declared the winner, because they protect different things.

## The shared problem

A drafted pleading must not leave the system without human approval, a requirement of CNJ Resolution 615 in the Brazilian judiciary. "We will remember to check" is not a guarantee. So where should the approval live?

## Approach A — Microsoft Agent Framework: `ApprovalRequiredAIFunction` (opt-in, runtime)

The Microsoft Agent Framework (GA, `Microsoft.Agents.AI` 1.10.0) offers human-in-the-loop approval by wrapping a function tool:

```csharp
AIFunction emit = new ApprovalRequiredAIFunction(AIFunctionFactory.Create(EmitPleading));
// agent.RunAsync(...) pauses and surfaces a ToolApprovalRequestContent;
// the human approves via request.CreateResponse(true) and the run resumes.
```

This is the right tool for an agent with **operations of varying risk**: wrap only the dangerous ones, leave the safe ones to run freely. The approval is **granular** (per tool call), it is **official**, and the framework handles the pause/resume and the request/response content natively. Where an agent does many things and only some need a gate, blocking everything would be wrong, so A is the better fit.

Its trade-off is worth stating: approval is **opt-in**. The default is no approval, so a sensitive tool that someone forgets to wrap **auto-invokes**. The responsibility to mark each sensitive operation sits with the developer.

This repo's `AgenticWorkflow.Maf` implements A faithfully against the GA API. The type names differ from older tutorials; the ones that compile against `Microsoft.Agents.AI` 1.10.0 are `ToolApprovalRequestContent`, `AsAIAgent`, and `AgentSession`. A key-gated `[SkippableFact]` test runs it against a real model and asserts both behaviors. It also checks the tool was genuinely invoked (a `ToolWasInvoked` flag), so "the unwrapped tool auto-invokes" is verified rather than merely inferred from a missing approval request: the wrapped tool pauses then runs once approved, the unwrapped one runs with no pause.

This comparison is scoped to MAF's tool-approval primitive (`ApprovalRequiredAIFunction`), not the whole Agent Framework runtime. MAF also offers session and workflow control that could encode broader orchestration or checkpointing; this repo isolates the approval-at-tool boundary because that is the official HITL primitive being compared against the structural gate.

## Approach B — structural gate at composition time (fail-fast)

The core `AgenticWorkflow` puts the guarantee in the **type graph**: the `Supervisor` requires an `IHumanGate`, and the DI registration deliberately provides **no default**. A host that forgets to wire a real gate **fails fast at resolve time** instead of auto-approving, and nothing reaches `Emitted` except through the gate.

```csharp
services.AddAgenticWorkflow();                    // registers everything EXCEPT a gate, on purpose
sp.GetRequiredService<IWorkflowOrchestrator>();   // throws — no IHumanGate to satisfy the Supervisor
```

This is the right tool for a **regulated flow with one mandatory emission point**, where "forgot to configure it" must mean "the system breaks," not "the system shipped without review." Its limitation is the mirror of A's strength: it is **coarse**, guarding the whole emission rather than individual operations, and it is a pattern for an explicit, deterministic flow rather than a conversational agent.

## The trade-offs

| Dimension | A — MAF opt-in | B — structural gate |
|---|---|---|
| Where the guarantee lives | runtime (the agent calls the tool) | composition (DI resolves the graph) |
| Granularity | per function / tool | per deliverable emission |
| Forgetting to configure | the tool auto-invokes (default: no approval) | the system fails at startup |
| Rejection | returns to the model as context to continue | ends the flow (`RejectedByHuman`) |
| Best for | varied sensitive actions inside one agent | a single, regulated emission point |
| Resume / checkpoint | native to the framework | not applicable (deterministic flow) |
| Framework coupling | the Agent Framework (GA) | none (plain dependency injection) |

Both rows are observable in this repo. The demo (`dotnet run --project src/AgenticWorkflow.Demo`) prints, side by side: B throwing at resolve when the gate is forgotten, and A's wrapped tool pausing for approval while the unwrapped one auto-invokes.

## How each side is evidenced — and why there is no `eval-results/` here

The two approval guarantees in this repository are evidenced differently because they are different kinds of property. That asymmetry is intentional, not a missing evaluation layer.

The structural gate claim is binary: can the workflow reach `Emitted` without a human approval? In the supported composition path, the answer is no. `AddAgenticWorkflow()` deliberately registers no default `IHumanGate`, so a host that forgets to provide one fails fast at resolve time; and inside the `Supervisor`, `Emitted` is reachable only after `IHumanGate.RequestApprovalAsync(...)` returns approval.

That kind of property is not usefully scored with a golden set. There is no gradient of “partially approved” to measure. The evidence is the composition / type graph plus tests: the DI fail-fast test, the approved path, the rejected-by-human path, and the invariant that review-rejected work never reaches the gate.

The Microsoft Agent Framework path is evidenced differently: its tests assert the runtime approval behavior around tools. A wrapped tool pauses for approval, while an unwrapped tool is actually invoked without an approval request. That demonstrates the comparison honestly: MAF provides granular, official, runtime approval; the structural gate provides fail-fast protection around a mandatory emission point.

That is why this repository has no `eval-results/` directory, while the companion `lexrag-dotnet` does. A RAG system’s quality is gradual and measurable: recall, faithfulness/groundedness, citation correctness, judge agreement. An approval gate’s core claim is an invariant: either the supported workflow can emit without approval, or it cannot. Forcing a numeric harness here would add a number without meaning. The honest evidence for this repository is the absence of an unsafe path through the supported workflow, not an eval score.

## The honest reading

These are not competitors; they are **layers that protect different things**. A real system could use both: the framework's per-tool approval for sensitive operations inside an agent, and a structural gate so the final emission of the deliverable can never escape review. The point is that **approval has more than one place to live, and the choice follows what you need to guarantee.**

Two honesties worth stating out loud:

- **Fail-fast at composition time is established software engineering**: making an invalid state unrepresentable and surfacing a missing dependency at startup. The contribution here is applying that lens to *human approval in a regulated agent flow*, not inventing the technique.
- **The framework path is GA and well designed.** It was implemented here against the real API, credited for what it does better (granular, official, native resume), and tested live, not strawmanned. A comparison only means something if both sides are built well.

## Why this matters for the Brazilian legal sector

CNJ Resolution 615 emphasizes human supervision, transparency, and the auditability and traceability of data sources, with human authority over AI-assisted output. A structural gate that cannot compose without a gate turns that supervision concern into **a property of the code**, not a checklist item that depends on someone remembering to mark a function. That is the value of B in this domain, and it is why the two approaches are worth showing side by side rather than choosing one in the abstract. The broader direction of an auditable, deterministic agent in a regulated setting is argued in work such as *Deterministic Legal Agents* (arXiv [2510.06002](https://arxiv.org/abs/2510.06002)), used here as an influence and a reference, not a claim of independent convergence.
