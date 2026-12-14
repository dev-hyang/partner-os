# CR-004: Migration path from the legacy `/partner` Notion queue

| | |
|---|---|
| Status | Accepted (plan) |
| Raised | 2026-12-13 by the lead |
| Decided | 2026-12-13 |
| Slice | S1 (after week 5) |

## Why
The legacy orchestrator has already produced queue rows, feedback and tuned rules in Notion. Starting the work instance from zero would lose that history, as well as the lead's real feedback labels.

## Change
- A migration plan: field and status mapping (`PQ-n` is kept as `legacyRef`).
- An idempotent importer with a dry-run report.
- A 1–2 week shadow run alongside `/partner`, then cut-over, with rollback by re-enabling the legacy schedule.
- Legacy feedback becomes a **private** evaluation set inside the work instance only.

## Impact
| Area | Impact |
|---|---|
| PRD sections | S1 "Related"; README docs list |
| ADRs | None (follows ADR-0011) |
| Schedule | After S1 week 5; the importer is a small separate task |
| Work already done | — |

## Decision
Accepted as a plan. The importer is built when the work-instance pilot starts.

## Implementation
Plan: `docs/migration/legacy-notion-queue.md` (commit b4ad553). Code: not started.
