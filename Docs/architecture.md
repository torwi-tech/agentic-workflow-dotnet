# Architecture — agentic-workflow-dotnet

A small multi-agent system with one responsibility per part, each testable in isolation. The orchestration is plain, deterministic code over ports and adapters: the `AgenticWorkflow` core depends only on `Microsoft.Extensions.AI` abstractions, and every model call, the precedent source, and the human gate sit behind ports with deterministic in-process fakes. That is what lets the build and the full test suite run with no key and no Docker.

## Components

### Ports (`Abstractions.cs`)
- `IAgent`: a role (`Research` / `Draft` / `Review`) exposing `RunAsync(WorkflowState)`.
- `IPrecedentSource`: `FindAsync(query, top)` returns ranked `Precedent`s, the research input.
- `IHumanGate`: `RequestApprovalAsync(WorkflowResult)` returns the human decision. **No default implementation is registered** (ADR 0002).
- `IWorkflowOrchestrator`: `RunAsync(task)` returns the terminal `WorkflowResult`.

### Orchestration (`Orchestration/Supervisor.cs`)
The supervisor runs an explicit, auditable sequence rather than a model-driven loop:
1. **Research** once, populating `state.Precedents` and `state.Research`.
2. **Draft → Review** loop, capped at `WorkflowOptions.MaxDraftAttempts` (default 2). A rejected review feeds its issues into the next draft.
3. If the review never approves within the cap, the run ends as `RejectedByReview` and the human gate is never reached.
4. If approved, the result goes to the **human gate**, and the outcome is `Emitted` (approved) or `RejectedByHuman` (declined).

Every step appends to a `Trace`, so each run records its own decision path.

### Agents (`Agents/Agents.cs`)
Each agent is a thin role over an `IChatClient`:
- **ResearchAgent**: pulls the top precedents from `IPrecedentSource` and asks the model to summarize them into notes carrying `[Fonte: id]` citations.
- **DraftAgent**: drafts the deliverable from the research only, carrying the citations forward; on a redraft it also receives the review's issues. Increments `DraftAttempts`.
- **ReviewAgent**: checks coherence, contradictions, and citations, and parses a `VEREDITO: APROVADO` / `VEREDITO: REVISAR` verdict (plus issue lines) into a `ReviewVerdict`.

### Adapters (keyless fakes, behind the ports)
- **`Ai/CannedAgentChatClient`**: a deterministic `IChatClient` that plays each role by its system-prompt marker (`[RESEARCH]` / `[DRAFT]` / `[REVIEW]`). It makes the loop demonstrable without a key: a draft with no `[Fonte: …]` citation is failed by the review, which forces a redraft.
- **`Precedents/InMemoryPrecedentSource`**: a small precedent catalog ranked by term overlap, a lexical stand-in for retrieval.
- **`Precedents/JsonFilePrecedentSource`**: a second `IPrecedentSource` adapter that loads a JSON file from disk and applies the same term-overlap ranking. Drop-in replacement for the in-memory catalog when the precedent list must be updated without recompiling (ADR-0006 — Precedent source behind a port). Registered via `AddJsonPrecedentSource(filePath)`.
- **`HumanGate/HumanGates`**: `AutoApproveGate` (marked demo-only) and `DelegateHumanGate` for the demo and tests.

### Composition (`ServiceCollectionExtensions.cs`)
`AddAgenticWorkflow` wires the canned chat client, the in-memory precedents, the three agents, and the supervisor, but **registers no `IHumanGate`**, so a host that forgets a real gate fails fast at resolve time instead of silently auto-approving. `AddAgenticWorkflowDemo` adds the auto-approving gate explicitly for demos and tests.

## Architectural constraints
1. **Core depends only on `Microsoft.Extensions.AI` abstractions.** The agent shape maps onto Semantic Kernel / the Microsoft Agent Framework without coupling to a preview API.
2. **Every model call, precedent source, and gate sits behind a port.** Provider and source are swapped by configuration, with deterministic fakes as the default.
3. **No emission without human approval.** `Emitted` is reachable only through an `IHumanGate` approval, and the gate has no default registration, so the rule is enforced structurally.
4. **Explicit orchestration over a model-driven loop.** The sequence is reproducible and auditable for a regulated deliverable.
5. **Citations propagate end to end.** Research carries into the draft, and the review rejects a draft that drops them.

## Outcomes
A run ends in exactly one terminal status:

| Status | Meaning |
|---|---|
| `Emitted` | Review approved and the human gate approved. |
| `RejectedByHuman` | Review approved, but the human gate declined. |
| `RejectedByReview` | The review never approved within `MaxDraftAttempts`; the human gate is never reached. |

`PendingHumanReview` is the transient state handed to the gate, never a terminal result.

## Known limitations and escalation paths
Trade-offs accepted at proof-of-concept scope. Each has an evolution path that does not change a port.

| # | Limitation | Where | Escalation |
|---|---|---|---|
| 1 | Chat model is a deterministic keyless fake | `Ai/CannedAgentChatClient` | Register a real `IChatClient` (Azure OpenAI / OpenAI), configuration only. |
| 2 | Precedent source is an in-memory lexical catalog | `Precedents/InMemoryPrecedentSource` | An `IPrecedentSource` backed by retrieval (RAG); see the [lexrag-dotnet](https://github.com/torwi-tech/lexrag-dotnet) companion. |
| 3 | The gate fakes auto-approve / delegate | `HumanGate/HumanGates` | An `IHumanGate` that posts to a real approval queue and waits for a person. |
| 4 | Review-verdict parsing is text-based (`VEREDITO:`) | `Agents/ReviewAgent` | Structured output (a typed verdict over `Microsoft.Extensions.AI`) once a real model is wired. |
| 5 | Redraft feedback is appended as plain text | `Agents/DraftAgent` | Structured revision instructions with per-issue tracking. |
| 6 | A single deliverable type (legal pleading) | core | The roles are generic; the prompts and precedents specialize per deliverable. |

## ADRs
The decisions behind this design live as ADRs in [`adr/`](adr/). Each follows Context, Decision, Consequences, Alternatives, and the conditions that would make us revisit it.

| # | Decision |
|---|---|
| [0001](adr/0001-explicit-supervisor-orchestration.md) | Explicit supervisor orchestration over a model-driven agent loop |
| [0002](adr/0002-mandatory-human-gate-no-default.md) | Mandatory human gate with no default registration (fail-fast) |
| [0003](adr/0003-ports-and-keyless-fakes.md) | Ports + deterministic keyless fakes (offline build and tests) |
| [0004](adr/0004-citation-propagation.md) | Citation propagation through the agent chain |
| [0005](adr/0005-bounded-redraft-loop.md) | Bounded draft/review loop with terminal outcomes |
| [0006](adr/0006-precedent-source-port.md) | Precedent source behind a port (RAG-backed in production) |
| [0007](adr/0007-human-in-the-loop-conformance.md) | Human-in-the-loop conformance (CNJ Res. 615 + LGPD) |
