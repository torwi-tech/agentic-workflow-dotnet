# ADR 0007 — Human-in-the-loop conformance (CNJ Res. 615 + LGPD)

## Context
AI used in the Brazilian judiciary is governed by **CNJ Resolution 615/2025**, which emphasizes human supervision of AI output and the traceability of the sources it relies on. A system that produces legal deliverables should make those two requirements **structural properties**, so they cannot be quietly skipped, and it should keep personal data out of the model boundary (LGPD). This is specific to the Brazilian legal sector, the domain this proof-of-concept targets.

## Decision
The design operationalizes two concerns CNJ 615 emphasizes, human supervision and source traceability, as structural properties enforced by the code rather than conventions stated in docs:
- **Human supervision** → mandatory human gate with no default (ADR 0002): nothing is `Emitted` without a person approving.
- **Source citation** → citations propagate and are checked through the chain (ADR 0004): a draft that drops its sources is sent back, not approved. The precedent catalog itself carries `CNJ-Res-615` as a first-class entry, so the rule is visible in the domain data.
- **Data boundary (LGPD)** → the PoC uses only public precedents and carries no personal data. A real deployment keeps personal data out of prompts and telemetry, a boundary mirrored from the `lexrag-dotnet` companion's data-boundary ADR.

## Consequences
- Supervision and citation are properties of the **type graph**, so they survive refactors and new hosts.
- The design is **scoped to the Brazilian judiciary** by intent; the same shape generalizes to any regulated deliverable that requires review and provenance.
- This is **alignment with named requirements** rather than a compliance certification. The code makes the requirements hard to violate; it does not certify a deployment.

## Alternatives considered
- **Treat supervision and citation as guidelines** in docs: easy to drift from, impossible to enforce. Rejected; the whole value is that the code cannot ship without them.
- **A compliance checklist document only**: informative but unenforced. Rejected in favour of structural guarantees plus this record.

## Triggers for reassessment
- The regulation is updated, or a new jurisdiction applies → re-map the structural guarantees to the new requirements.
- A real model and telemetry are wired → add an explicit data-boundary adapter (redaction / field allow-list) before personal data can reach a provider.
