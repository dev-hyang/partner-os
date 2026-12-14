# CR-007: Gate dedupe on pairwise F1, not pairwise accuracy

| | |
|---|---|
| Status | Proposed |
| Raised | 2026-12-14 by build session S1 (week 2) |
| Decided | — |
| Slice | S1 |

## Why

PRD S1 §4 sets "Duplicate and link accuracy ≥ 0.85". `eval/README.md` ("Scoring") computes this as **pairwise accuracy over all request pairs**. The golden set has 43 requests, so 903 pairs, and only 12 of them are same-group pairs. A matcher that **never** proposes a duplicate scores 0.987 and passes the line.

The first eval run (week 2, deterministic fake embedding, all 60 scenarios) shows this:

| Duplicate threshold | Pairwise accuracy | Pairwise F1 | Same-group pairs found | Wrong pairs |
|---|---|---|---|---|
| 0.60 (default) | 0.987 ✓ | 0.00 | 0 of 12 | 0 |
| 0.25 (best F1) | 0.989 ✓ | 0.58 | 7 of 12 | 5 |
| 0.20 | 0.869 ✓ | 0.11 | 7 of 12 | 113 |

Accuracy is almost the same whether dedupe finds nothing or finds 7 of the 12 pairs, and it still passes when the matcher links 113 wrong pairs. F1 separates the three cases clearly. US-1 needs the cases told apart ("one Candidate with two linked signals").

## Change

- Gate dedupe on **pairwise F1** over request pairs (same-group = positive), with the pass line **≥ 0.85** kept from PRD §4.
- Keep pairwise accuracy in the report as information only.
- Optional, for the lead to choose: also report B-cubed F1, which weighs each signal equally regardless of group size.

## Impact

| Area | Impact |
|---|---|
| PRD sections | §4 metric row "Duplicate and link accuracy" → "Duplicate pairwise F1"; US-6 unchanged |
| ADRs | ADR-0007 §4 pass-line wording. ADR-0008 already uses "dedupe F1" for tuning and in "How we will know it was wrong" |
| Schedule | none; the runner already computes F1 (one line to switch the gate) |
| Work already done | reused: `tools/PartnerOs.Eval/Metrics.cs` reports F1 in the note column today |

## Decision

—

## Implementation

—
