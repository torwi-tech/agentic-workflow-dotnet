# ADR 0005 — Bounded draft/review loop with terminal outcomes

## Context
A first draft may fail review. The system should try to fix it, but retrying without a bound is unsafe: it can loop and run up cost against a real model. And when a run does not ship, the reason matters. "A person declined" is a different outcome from "the work never passed review."

## Decision
The draft/review loop is **bounded** and the outcomes are **explicit**:
- Draft → review repeats **while** the review rejects **and** `DraftAttempts < MaxDraftAttempts` (default 2). Each rejected review feeds its issues into the next draft.
- A run ends in exactly one terminal `WorkflowStatus`:
  - `Emitted`: review approved and the human gate approved;
  - `RejectedByHuman`: review approved, the human declined;
  - `RejectedByReview`: the review never approved within the cap, so **the human gate is never reached**.
- `PendingHumanReview` is the transient state handed to the gate, never a stored result.

Not reaching the gate on `RejectedByReview` is deliberate: a person should not be asked to approve work that the review step already rejected.

## Consequences
- Cost and latency are **bounded** by the attempt cap — no runaway loop.
- The three terminal outcomes are **distinguishable**, so a caller knows *why* a run did not ship, which a single boolean would hide.
- A persistently weak draft stops early, without bothering a human.

## Alternatives considered
- **Unbounded retry until approved**: risks infinite loops and unbounded cost against a real model. Rejected.
- **Single attempt, no correction**: wastes the cheap, structured feedback the review already produces. Rejected.
- **Always reach the human gate**: would ask a person to approve review-rejected work, blurring the two failure modes. Rejected.

## Triggers for reassessment
- The default cap of 2 proves too low or too high for a real model → make it per-deliverable or adaptive, and add backoff/telemetry on attempts.
- Reviews start carrying severity → let only blocking issues trigger a redraft, and surface advisory issues to the human gate.
