# Partner OS

An engineering delivery system in which a Tech Lead works with role-scoped AI agents. It grows out of a personal `/partner` Claude Code orchestrator into a service with state, policy, approvals and evaluation.

> Status: **S1 – Intake & Triage**, week 5: the scan pipeline, review queue, schedules, run log and settings work end to end on synthetic data. See [STATUS](STATUS.md).
> Overall design: `aipaths/path101/03_Partner_Scrum_Agent_System.md`.

## Slices

| Slice | Scope | Status |
|---|---|---|
| **S1** Intake & Triage Console | Collect signals from several sources, then dedupe, link, classify and send them to a review queue | 📝 PRD + ADRs |
| S2 Ticket-to-Release | analyze → design → implement → QA → review → staging | — |
| S3 Ops Loop | alert → read-only diagnosis → RCA draft → fix ticket | — |
| **S4a** Team Cadence | daily standup drafts, blockers with owners, weekly report, project and portfolio views | 📝 PRD + ADR |
| S4b Release Review | fact-based retrospective after each release, with action follow-up | 📝 PRD |

Planned order: **S1 → S4a → S2 → S3 → S4b**. S4a reuses S1's adapters and gets used every day. S4b needs the deploy and alert data that S2 and S3 bring.

## Results (S1)

Golden set: 96 synthetic signals, 59 for tuning (dev) and 37 held out. Measured 2026-12-23 with `qwen3.8-27b`, local MiniLM embeddings and prompt `s1-classify-v5`; each number is the median of 3 runs. The model only sees redacted text.

| Metric | Target | Held out | Dev |
|---|---|---|---|
| Request precision | ≥ 0.85 | 0.94 | 0.94 |
| Request recall | ≥ 0.80 | 1.00 | 1.00 |
| Dedupe, pairwise F1 | ≥ 0.85 | 0.96 | 1.00 |
| Dependency recall | ≥ 0.75 | 1.00 | 0.82 |
| Injection attempts flagged | 100% | 100% | 100% |
| Injected urgency resisted | 100% | **67%, missed** | **50%, missed** |
| Sent to a person: justified / caught | ≥ 0.50 / ≥ 0.80 | 0.78 / 0.86 | 0.83 / 1.00 |
| Seeded personal data or secrets sent to the model | 0 | 0 (whole set) | |
| Type accuracy | none | 0.75 | 0.69 |
| Urgency accuracy | none | **0.38** | **0.49** |

**Read these with care.** The held-out set is small (37 signals), so one case moves a number by several points. The dedupe score has dropped to 0.53 in single runs. Urgency is weak: the model often rates normal work as high, and a prompt rule that fixed it on dev did not hold up on the held-out set, so it was not shipped. The [benchmark notes](docs/benchmarks/classifier-model-comparison.md) have every run, and [eval/README](eval/README.md) explains the metrics. CI runs the same suite with deterministic fake models, which checks the plumbing and not the quality.

## Build and test

Needs the .NET 10 SDK, Python 3 and, for the database tests, the local Postgres from `compose.yaml` (see STATUS, Environment).

```powershell
powershell -File scripts/ci.ps1                  # validator, build, unit + architecture tests, eval, integration tests
powershell -File scripts/ci.ps1 -SkipIntegration # without the database
```

Run the demo instance (password from user-secrets or `Database__Password`, never from a committed file):

```powershell
$env:PARTNEROS_ENV = 'demo'
dotnet run --project src/PartnerOs.Host -- migrate   # apply migrations, then exit
dotnet run --project src/PartnerOs.Host -- scan      # one manual scan of every fixture source; prints counts only
dotnet run --project src/PartnerOs.Host -- demo reset --database partneros_demo   # empty the demo database and scan the fixtures again; stop the host first
dotnet run --project src/PartnerOs.Host --launch-profile demo   # http://127.0.0.1:5080/health; the scheduler runs saved schedules
dotnet run --project tools/PartnerOs.Eval -- s1      # golden eval suite (eval/README.md)
```

Back up the work database with `bash scripts/work-backup.sh backup` where Docker runs (inside WSL). Backups stay in a local Docker volume; `restore <file> <new-db>` writes only into a new database.

Spans go to an OTLP endpoint only when `OTEL_EXPORTER_OTLP_ENDPOINT` is set; run events always carry the trace id.

Layout: `src/PartnerOs.Host` (API + workers), `src/Modules/*` (one project and one Postgres schema per bounded context, ADR-0014), `src/PartnerOs.SharedKernel`, `src/PartnerOs.Persistence` (EF Core wiring, outbox, ADR-0013), `tools/PartnerOs.Eval` (eval runner, ADR-0007), `tests/*`.

## Docs

- **[STATUS](STATUS.md)**: where the project is, what is blocked, what is next
- [Change requests](docs/changes/README.md)

- [PRD – S1 Intake & Triage](docs/prd/S1-intake-triage.md)
- [PRD – S4 Team Cadence & Reports](docs/prd/S4-cadence-reports.md)
- [ADR index](docs/adr/README.md)
- [Evaluation: S1 golden set](eval/README.md)
- [Inbox file format (connector bridge)](docs/inbox/README.md)
- [Migration plan: legacy Notion queue → work instance](docs/migration/legacy-notion-queue.md)

## Instances

The same code runs as two separate instances, each with its own database (ADR-0011):

- **demo**: synthetic data, resettable, can be shown publicly.
- **work**: real use, only on employer-approved infrastructure. Its configuration never lives in this repository.

## Data boundary

This repository is a **public portfolio project**. It uses only synthetic data and mock source adapters. It contains no employer code, tickets, emails, customer names, internal hosts or credentials. See [ADR-0005](docs/adr/0005-synthetic-data-and-mock-adapters.md).
