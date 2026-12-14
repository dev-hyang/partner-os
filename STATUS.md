# Partner OS · Status

> Updated **2026-12-14** by the requirements session · Current: **S1 week 1 of 5**
> Build sessions update this file at each milestone and whenever they hit a blocker. It should fit on one screen.

## Progress

| Slice | Progress | State |
|---|---|---|
| **S1** Intake & Triage | ▓▓░░░░░░░░ ~15% | Week 1: design ✔, golden set ✔, local DB ✔, solution skeleton + CI ☐ |
| S4a Team Cadence | ░░░░░░░░░░ 0% | PRD + ADR ✔, starts after S1 |
| S2 Ticket-to-Release | — | Not designed yet |
| S3 Ops Loop | — | Not designed yet |
| S4b Release Review | ░░░░░░░░░░ 0% | PRD ✔, after S3 |

## S1 milestones

| Week | Deliverable | State |
|---|---|---|
| 1 | ADRs accepted; synthetic fixtures (60 signals + catalog); golden labels; solution skeleton with CI | ◐ skeleton + CI left |
| 2 | Ingest → filter → embed → classify → validate pipeline with traces; scheduler and run log backend; first eval run | ☐ |
| 3 | Review queue UI; schedules page and run log UI; red-team cases | ☐ |
| 4 | Settings tabs and role-based UI; tuning on hold-out | ☐ |
| 5 | Remaining settings tabs; demo seed and reset; README results; then work-instance pilot | ☐ |

## Blocked / needs a decision

Each line gives what is blocked → the ask → who → by when.

| Item | Ask | Who | Needed by |
|---|---|---|---|
| CI can only run locally: the repo has no remote | Create a personal GitHub repo and add it as `origin` via the personal SSH alias | Lead | Week 1 end (local CI script works meanwhile) |
| Embedding model (ADR-0008 is still Proposed) | Pick a hosted API or a local model after a small benchmark | Lead + S1 session | Week 2 start |
| UI stack (PRD S1 open question 1) | Confirm React + Vite, or choose Blazor | Lead | Week 3 start |
| Node.js is not installed (needed for a React UI) | Approve the install location, per the global rule | Lead | Week 3 start |

## Next

- S1 week 1: .NET 10 solution skeleton (modules per ADR-0002), first migrations against the demo DB, fixture source adapter, golden-set validator in CI.

## Changes

| Open CRs | — |
|---|---|
| Accepted, not built | CR-001 schedules and run log · CR-002 settings and roles · CR-003 instance guard, seed and reset · CR-004 Notion importer · CR-005 S4 |

Index: [docs/changes](docs/changes/README.md)

## Environment

- .NET SDK 10.0.404 on Windows ✔. Docker Engine in WSL Ubuntu 24.04 ✔.
- Postgres 17 + pgvector: demo at `127.0.0.1:5433`, work at `127.0.0.1:5434`. Passwords are in `.env`, which is git-ignored.
- Keep an Ubuntu terminal open (`wsl -d Ubuntu-24.04`). Otherwise WSL stops after about a minute and the databases stop with it.
