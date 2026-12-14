# Partner OS · Status

> Updated **2026-12-14** by the S1 build session · Current: **S1 week 1 of 5 done**, week 2 next
> Build sessions update this file at each milestone and whenever they hit a blocker. It should fit on one screen.

## Progress

| Slice | Progress | State |
|---|---|---|
| **S1** Intake & Triage | ▓▓░░░░░░░░ ~20% | Week 1 ✔: design, golden set, local DB, solution skeleton + local CI |
| S4a Team Cadence | ░░░░░░░░░░ 0% | PRD + ADR ✔, starts after S1 |
| S2 Ticket-to-Release | — | Not designed yet |
| S3 Ops Loop | — | Not designed yet |
| S4b Release Review | ░░░░░░░░░░ 0% | PRD ✔, after S3 |

## S1 milestones

| Week | Deliverable | State |
|---|---|---|
| 1 | ADRs accepted; synthetic fixtures (60 signals + catalog); golden labels; solution skeleton with CI | ✔ (GitHub CI waits for a remote) |
| 2 | Ingest → filter → embed → classify → validate pipeline with traces; scheduler and run log backend; first eval run | ☐ |
| 3 | Review queue UI; schedules page and run log UI; red-team cases | ☐ |
| 4 | Settings tabs and role-based UI; tuning on hold-out | ☐ |
| 5 | Remaining settings tabs; demo seed and reset; README results; then work-instance pilot | ☐ |

Week 1 skeleton: 5 modules with one schema each (ADR-0014), outbox (ADR-0013), `PARTNEROS_ENV` guard + `/health`, fixture adapter tested on all 60 signals, 106 tests, `scripts/ci.ps1`, migrations applied to the demo DB (commit 07d4ed2).

## Blocked / needs a decision

Each line gives what is blocked → the ask → who → by when.

| Item | Ask | Who | Needed by |
|---|---|---|---|
| GitHub CI cannot run: no remote (`.github/workflows/ci.yml` is ready) | Create a personal GitHub repo and add it as `origin` via the personal SSH alias | Lead | Week 2 start (local `scripts/ci.ps1` passes meanwhile) |
| Testcontainers cannot reach Docker from Windows: dockerd in WSL listens only on its unix socket | Accepted fallback: local runs use a throwaway DB on the demo server (created and dropped per run). Optional: expose dockerd to Windows (daemon config change in WSL, your call) | Lead | None (CI on GitHub uses Testcontainers) |
| Embedding model (ADR-0008 is still Proposed) | Pick a hosted API or a local model after a small benchmark | Lead + S1 session | Week 2 start |
| ADR-0013 outbox, ADR-0014 module map (both Proposed) | Accept or amend | Requirements session | Week 2 start |
| UI stack (PRD S1 open question 1) | Confirm React + Vite, or choose Blazor | Lead | Week 3 start |
| Node.js is not installed (needed for a React UI) | Approve the install location, per the global rule | Lead | Week 3 start |

## Next

- Week 2: ingest worker (fixture sources → `intake.signals`, cursors), deterministic filter step, scheduler (Cronos, advisory lock) and run-log writer with redaction, eval runner skeleton.

## Changes

| Open CRs | CR-006 PRD §5.7 vs §5.6 wording (Proposed) |
|---|---|
| Accepted, not built | CR-001 schedules and run log · CR-002 settings and roles · CR-003 instance guard ✔, seed and reset, UI banner · CR-004 Notion importer · CR-005 S4 |

Index: [docs/changes](docs/changes/README.md)

## Environment

- .NET SDK 10.0.404 on Windows ✔. Docker Engine in WSL Ubuntu 24.04 ✔. `dotnet-ef` is a local tool (`dotnet tool restore`).
- Postgres 17 + pgvector: demo at `127.0.0.1:5433` (week 1 migrations applied), work at `127.0.0.1:5434` (untouched). Passwords are in `.env`, which is git-ignored.
- Keep an Ubuntu terminal open (`wsl -d Ubuntu-24.04`). Otherwise WSL stops after about a minute and the databases stop with it.
