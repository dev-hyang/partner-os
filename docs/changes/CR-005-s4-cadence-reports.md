# CR-005: Team cadence and release review; slice order S1 → S4a → S2 → S3 → S4b

| | |
|---|---|
| Status | Accepted |
| Raised | 2026-12-14 by the lead |
| Decided | 2026-12-14 |
| Slice | S4 (split into S4a and S4b) |

## Why
The daily standup, weekly status and post-release retrospective are built by hand from tickets, MRs and memory. The lead wants reports that help the team **take ownership and move faster**, not reporting for its own sake, and that never assign blame. The original S4 line ("Refinement / Planning / Daily / Review / Retro") was too thin to build from.

## Change
- **S4a**:
  - Daily standup drafts per person, reviewed before they are shared, with blockers first in the meeting.
  - Rule-based blocker detection; every blocker gets a next-action owner and a date, and is carried over until resolved.
  - A weekly report in 8 fixed sections.
  - A Project entity with rule-based health (schedule, scope, blockers, dependencies, budget), plus portfolio and project views.
- **S4b**: a fact-based Release Review (release facts including DORA, a timeline, patterns with evidence, follow-up on the last actions, and at most 3 new actions). It can replace the classic retro if the team chooses async mode.
- **Principles**: ownership not blame; no per-person productivity scoring; people see their own entry first; facts are computed, not generated; asks are tracked until done; unblocking gets credit.
- **Slice order** changes from S1 → S2 → S3 → S4 to **S1 → S4a → S2 → S3 → S4b**.

## Impact
| Area | Impact |
|---|---|
| PRD sections | New PRD S4 v0.1 |
| ADRs | New ADR-0012 (FactSet + validated narrative + template fallback) |
| Schedule | S4a about 4 weeks right after S1; S4b about 3 weeks after S3 |
| Work already done | S1 adapters, scheduler and settings are reused by S4a |
| Precondition | Before using S4a on real data: team consent, plus a manager or HR check (activity summaries can read as employee monitoring) |

## Decision
Accepted.

## Implementation
Design: commit d8a38c8. Code: not started.
