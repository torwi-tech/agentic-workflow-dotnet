# ADR 0003 — Ports and deterministic keyless fakes

## Context
The system should build, test, and run **offline** (no API key, no Docker) so the suite is fast and free, the design is provable without a paid dependency, and anyone can clone and run it. That is only possible if every external dependency has a deterministic in-process stand-in.

## Decision
Every external dependency sits **behind a port** with a deterministic keyless fake as the default:
- chat model → `IChatClient`, faked by `CannedAgentChatClient`;
- precedent source → `IPrecedentSource`, faked by `InMemoryPrecedentSource`;
- human approval → `IHumanGate`, faked by `AutoApproveGate` / `DelegateHumanGate` for demos and tests.

`CannedAgentChatClient` plays each role by its system-prompt marker (`[RESEARCH]` / `[DRAFT]` / `[REVIEW]`) and carries real behaviour: it only "approves" a draft that carries a `[Fonte: …]` citation, so the redraft loop and the review verdict are demonstrable without a model. Real providers drop in by replacing DI registrations, with no change to the agents.

## Consequences
- CI is **keyless and deterministic**: `dotnet test` proves the orchestration on every run with no network and no secret in the pipeline.
- The expensive, non-deterministic part (a real LLM) is isolated to one adapter; swapping it does not touch the supervisor or the agents.
- The fakes are **lexical and illustrative** rather than semantic. They validate control flow and contracts, not answer quality. Real-model behaviour is out of scope for the keyless suite.

## Alternatives considered
- **Integration tests against a real model**: validates real behaviour but is slow, flaky, costs money, and needs a key in CI. Rejected as the default; it belongs in an opt-in, key-gated suite.
- **Mocking frameworks for the chat client**: works, but a small role-playing fake reads better and encodes the contract (citations in, verdict out) in one place.

## Triggers for reassessment
- Real-model behaviour needs validating → add an **opt-in, key-gated** test layer (skipped without a key, like the integration tests in the `lexrag-dotnet` companion), keeping the keyless suite as the merge gate.
- The fakes start to drift from the real contract → tighten them against a recorded real-model transcript.
