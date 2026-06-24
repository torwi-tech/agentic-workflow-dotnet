# ADR 0006 — Precedent source behind a port (RAG-backed in production)

## Context
The research agent needs relevant precedents to summarize. In the proof-of-concept these come from a small in-memory catalog ranked by term overlap. In production, that input is **retrieval**: semantic search over a real corpus of súmulas, decisions, and statutes. The orchestration should not care which it is.

## Decision
Research depends on the **`IPrecedentSource`** port (`FindAsync(query, top)`), never on a concrete store. The default adapter is `InMemoryPrecedentSource` (a lexical, illustrative catalog). A retrieval-backed source, for example the [lexrag-dotnet](https://github.com/torwi-tech/lexrag-dotnet) companion, which does hybrid retrieval with citations over a Brazilian legal corpus, drops in **behind the same port**, with no change to the research agent or the supervisor.

## Consequences
- The agent workflow and the retrieval system are **decoupled but composable**: two portfolio pieces that connect through one contract (`Precedent { Id, Summary }` and the `[Fonte: id]` citation shape).
- The in-memory catalog is a lexical stand-in. Its ranking quality is not what matters here; what matters is the contract the real source will satisfy.
- Moving to production is a **configuration swap** rather than a rewrite.

## Alternatives considered
- **Hardcode retrieval into the research agent**: couples orchestration to a specific store and makes the keyless build impossible. Rejected.
- **No abstraction, just the in-memory list**: fine for a demo, but it could not be swapped for a real corpus without touching the agent. Rejected.

## Triggers for reassessment
- A real corpus is wired → point `IPrecedentSource` at the retrieval service and align the `Precedent.Id` with that corpus's citation ids, so `[Fonte: id]` resolves end to end.
- Research needs metadata beyond a summary (court, date, authority) → enrich the `Precedent` record; the port signature absorbs it.
