# ADR 0001 — Explicit supervisor orchestration over a model-driven agent loop

## Context
A multi-agent system can decide its own control flow in two broad ways. In a **model-driven loop**, the model chooses the next agent or tool at each step (group-chat, handoff, magentic-style orchestration). In an **explicit sequence**, the control flow is coded and the agents only fill their roles. The deliverable here is a legal pleading produced for a regulated setting, where the value is a reviewable, reproducible result rather than autonomous exploration.

## Decision
The `Supervisor` runs an **explicit, deterministic sequence** in code: research once, then a draft/review loop bounded by `MaxDraftAttempts`, then the human gate. The model is never asked to decide the next step. Each step appends to a `Trace`, so the decision path of every run is recorded and inspectable.

## Consequences
- Runs are **reproducible** and the control flow is **auditable**: the same inputs drive the same path, and the trace shows exactly what happened.
- The flow is **bounded** by construction (the attempt cap), so it cannot loop indefinitely or run up unbounded cost.
- It is **less autonomous**: the system cannot invent a new step or reorder the pipeline. Adding a stage is a code change, not a prompt change.
- Each agent is still a thin role over `IChatClient`, so the same shape maps onto Semantic Kernel or the Microsoft Agent Framework if a model-driven phase is later wanted.

## Alternatives considered
- **Fully model-driven loop** (let the model route between agents): more flexible for open-ended tasks, but harder to reproduce, audit, and bound. Rejected as the default for a regulated deliverable; kept as a natural extension behind the same `IChatClient` ports.
- **A rules engine / workflow DSL**: more configurable, but heavier than a PoC needs and less transparent than plain code for this size.

## Triggers for reassessment
- Deliverable types multiply and need dynamic routing → introduce a model-driven planner for the exploratory part, behind the existing ports, while keeping the bounded loop and the human gate.
- The trace stops being enough to explain a run → add structured, per-step telemetry (OpenTelemetry spans) without changing the orchestration shape.
