# Design notes

Personal notes on the decisions already made and where I would take this next.

---

## What is already built and why it is built that way

### Explicit orchestration over a model-driven loop

The `Supervisor` is a hand-written loop: research once, draft, review, redraft if needed, then human gate. The sequence is deterministic code, not a model deciding what to call next.

I made that choice because the deliverable is a legal pleading in a Brazilian judicial context, and I needed the sequence to be reproducible and auditable. A model-driven loop can reach the same output in different ways on different runs, which makes a trace hard to interpret after the fact. The explicit supervisor produces a trace that reads like a decision log, not a tool-call dump.

The cost is rigidity. The loop does not adapt to an unusual task that might benefit from a second research pass or a different agent order. That tradeoff is acceptable at proof-of-concept scope, and the ADR records it.

### No default IHumanGate

`AddAgenticWorkflow()` deliberately omits an `IHumanGate` registration. A host that forgets to wire a real gate fails at DI resolve time. Nothing reaches `Emitted` without passing through the gate.

The alternative is to register a default that logs a warning. I considered it and rejected it: a warning that nobody reads is not a safety property. An exception on startup is. The goal here is that "forgot to configure" means "system breaks" rather than "system silently auto-approves." That is the only guarantee worth having in a regulated workflow.

### Citation as a Supervisor invariant

The `ReviewAgent` checks for `[Fonte: id]` in the draft. But the `Supervisor` also checks before calling the review model, not only inside the agent. This is the structural version of the same invariant: even if someone wires a review agent that forgets to check, the supervisor will not emit an uncited draft.

The CNJ Resolucao 615 requires source traceability for AI-assisted judicial output. Putting the citation check at two levels makes it harder to accidentally break through a bad implementation of a review agent.

### MAF comparison scope

The `AgenticWorkflow.Maf` project demonstrates the Microsoft Agent Framework's `ApprovalRequiredAIFunction` specifically. That is the official HITL primitive from the framework, and I wanted to compare it honestly against the structural gate rather than pick one by assertion.

The comparison is narrow on purpose. The Agent Framework does more: session management, checkpoint/resume, tool routing. This repo only touches the approval boundary because that is the single dimension being compared. The MAF test is `[SkippableFact]` gated on a real API key, so the keyless build stays fully green.

---

## What I would build next

### Persistent IHumanGate with a real approval queue

The `AutoApproveGate` is marked demo-only and the `DelegateHumanGate` is test infrastructure. A production gate would post the pending `WorkflowResult` to a durable queue, an inbox, or a web UI, then wait for a person to act. The port is already the right shape for this: `RequestApprovalAsync` is async, so the implementation can await a webhook, a polling loop, or a notification.

The interesting engineering problem is durability. If the application restarts while the gate is waiting, the pending approval is lost. Solving that requires persisting the `WorkflowResult` before calling the gate, and correlating the approval response back to the correct run. A simple approach: write a row to a database before the gate call, poll on a status column, and update it from the approval handler. No new abstractions needed beyond `IHumanGate`.

### Keyed IChatClient per agent

Right now all three agents share one `IChatClient` registration. In production you would want different models for different roles: a smaller, faster model for research summarization, a larger one for drafting legal prose, and a model with good structured-output support for parsing review verdicts.

The Microsoft.Extensions.AI abstractions support keyed registrations. Wiring them is a configuration change in `ServiceCollectionExtensions`, not a change to any agent. The agents already take `IChatClient` by constructor, so switching from a single shared client to per-agent clients is a one-line change per agent registration.

### Richer precedent retrieval via the lexrag source

The `InMemoryPrecedentSource` ranks by term overlap. It works well enough to drive a canned demo but it does not retrieve anything a lawyer would not already know to search for. The `IPrecedentSource` port exists precisely so a retrieval-backed adapter can replace it without touching the agents or the supervisor.

The companion `lexrag-dotnet` does hybrid retrieval (keyword plus vector) over a Brazilian legal corpus. Wiring it here is: implement `IPrecedentSource` against the lexrag retrieval API, register it via `AddJsonPrecedentSource` (or a dedicated extension), and the rest of the system picks up richer precedents with no other changes. The `Precedent.Id` aligns with the lexrag citation id, so `[Fonte: STJ-Tema-566]` in a draft resolves back to a real corpus entry.

### Durable trace persistence

Each run produces a `WorkflowResult` with a `Steps` list. Right now that lives in memory for the duration of the run. An auditor reviewing a decision six months later needs it persisted somewhere.

The straightforward path: write the final `WorkflowResult` (as JSON) to a document store keyed by a run id before returning from `Supervisor.RunAsync`. The `Supervisor` already has an optional `ILogger` dependency, so adding an optional `IWorkflowTraceStore` parameter follows the same pattern. A production host wires a real store; the keyless build and tests wire nothing.

---

## On the ports-and-adapters claim

A ports-and-adapters structure only earns its name if the second adapter actually exists. Until this task, `IPrecedentSource` had one implementation. A port with one adapter is aspirational. The `JsonFilePrecedentSource` added here is the second adapter: same port, different backing. Now the claim is load-bearing rather than descriptive.
