# ADR 0004 — Citation propagation through the agent chain

## Context
A deliverable built from sources has to carry its provenance. In an agent chain, citations are easy to lose between steps: research finds sources, but the draft can paraphrase them away, and nothing downstream notices. In a legal setting, source traceability matters. CNJ Resolution 615 emphasizes auditability and the traceability of the sources an AI output relies on.

## Decision
Citations propagate through the whole run and are **checked**, not just requested:
- **Research** emits notes carrying `[Fonte: id]` citations, one per precedent it used.
- **Draft** is instructed to use **only** the research and to carry the `[Fonte: id]` citations forward.
- **Review** rejects a draft that does not carry a citation. In the keyless `CannedAgentChatClient` this is explicit (`VEREDITO: REVISAR — incluir citações das fontes`), so a citation-less draft is sent back through the redraft loop rather than approved.

So a draft that drops its sources cannot reach the human gate: the review step forces the correction.

## Consequences
- Provenance is **enforced by a step in the pipeline**, not left to the draft model's goodwill.
- The `[Fonte: id]` contract is shared with the retrieval companion (`lexrag-dotnet`), so a RAG-backed precedent source lines up with the same citation shape.
- It is a **presence** check rather than a correctness check: that a citation exists and is carried forward, not that it is the perfect authority. A real review model strengthens the judgement, and the structural guarantee stays the same.

## Alternatives considered
- **Prompt-only** ("please cite your sources"): relies on the model obeying, with no backstop. Kept as the instruction, but paired with the review check.
- **Post-hoc citation check after emission**: detects the problem but does not force a fix before a person sees it. Rejected, because the check belongs before the gate, inside the loop.

## Triggers for reassessment
- Pinpoint or span-level citations are needed → enrich the `Precedent` model and tighten the review check to match.
- A real review model is wired → move from "citation present" to "citation supports the claim" without changing where the check sits.
