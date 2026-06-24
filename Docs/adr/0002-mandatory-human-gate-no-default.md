# ADR 0002 — Mandatory human gate with no default registration

## Context
When agents produce a **business deliverable** rather than developer tooling, the failure that matters is silent auto-emission: a drafted legal pleading leaving the system without a person having approved it. A human approval step that is merely a convention (easy to skip, easy to default to "yes") does not provide that guarantee.

## Decision
Approval is enforced as a **structural property** of the type graph:
- `Emitted` is reachable **only** through an `IHumanGate` returning approval.
- `AddAgenticWorkflow` wires every dependency **except** the gate. There is **no default `IHumanGate`**, so resolving the `Supervisor` in a host that forgot to register one **fails fast at resolve time** instead of quietly auto-approving.
- The auto-approving gate is opt-in and clearly named: `AddAgenticWorkflowDemo` (or constructing `AutoApproveGate` directly, which is marked "demo only; never use in production").

## Consequences
- A forgotten gate is a **startup error** rather than a production incident, because the dangerous default does not exist.
- "A person approved this" is enforced by the type graph, so it survives refactors and new hosts.
- Demos and tests must **opt in** to a gate (auto-approve or a delegate), which is the correct friction: the convenient path is also the explicit one.

## Alternatives considered
- **Register `AutoApproveGate` by default**: convenient, but it makes "ship without review" the path of least resistance. Rejected: the whole point is that auto-approval cannot be the accident.
- **A configuration flag** (`RequireHumanApproval = true/false`): still leaves a supported code path that emits without a person. Rejected for the same reason.

## Triggers for reassessment
- Approval becomes asynchronous (a queue, a ticket, a person who answers later) → the `IHumanGate` port already models this as an awaitable; add an adapter that posts and waits, and keep the no-default rule.
- Multiple approver roles or escalation are needed → compose gates behind the same port; do not introduce a default.
