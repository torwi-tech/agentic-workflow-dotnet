# Requirements — agentic-workflow-dotnet

Proof-of-concept scope: demonstrate a supervised multi-agent workflow that turns a single request into a reviewed business deliverable, with a mandatory human approval step, runnable offline.

## Functional

| # | Requirement |
|---|---|
| FR-01 | A supervisor orchestrates Research, Draft, and Review agents from a single task to a terminal result. |
| FR-02 | Research retrieves precedents from an `IPrecedentSource` and summarizes them into notes carrying `[Fonte: id]` citations. |
| FR-03 | Draft produces the deliverable from the research only, carrying the citations forward. |
| FR-04 | Review returns an approve/revise verdict; a revise verdict carries its issues into the next draft. |
| FR-05 | The draft/review loop is bounded by `MaxDraftAttempts`; exceeding it without approval ends as `RejectedByReview`. |
| FR-06 | Emission requires an `IHumanGate` approval; the result is `Emitted` or `RejectedByHuman`. |
| FR-07 | No default `IHumanGate` is registered; a missing gate fails fast at resolve time. |
| FR-08 | Each run records a step trace of its decision path. |

## Non-functional

| # | Requirement |
|---|---|
| NFR-01 | Builds, tests, and runs with no API key and no Docker, using deterministic fakes behind every port. |
| NFR-02 | Real providers (chat model, precedent source, human gate) drop in by replacing DI registrations, without changing the agents or the supervisor. |
| NFR-03 | Orchestration is deterministic and auditable: explicit code rather than a model-driven loop, and every run yields a step trace. |
| NFR-04 | The core depends only on `Microsoft.Extensions.AI` abstractions, with no preview-API coupling. |
| NFR-05 | Targets `net8.0`; CI builds and tests on Linux with no paid dependency in the merge path. |
| NFR-06 | Human-in-the-loop approval and citation propagation are structural properties, operationalizing the human-supervision and source-traceability concerns CNJ Resolution 615 emphasizes for AI in the judiciary. |
