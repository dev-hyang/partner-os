# Partner OS

An engineering delivery system in which a Tech Lead works with role-scoped AI agents. It grows out of a personal `/partner` Claude Code orchestrator into a service with state, policy, approvals and evaluation.

> Status: **S1 – Intake & Triage**, week 3: classify and validate with the Claude API behind `IChatClient` (schema-constrained, no tools, a deterministic fake in CI), scored by the eval runner. Before that: ingest, filter, embed and match (pgvector), scheduler and run log. See [STATUS](STATUS.md).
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
dotnet run --project src/PartnerOs.Host --launch-profile demo   # http://127.0.0.1:5080/health; the scheduler runs saved schedules
dotnet run --project tools/PartnerOs.Eval -- s1      # golden eval suite (eval/README.md)
```

Spans go to an OTLP endpoint only when `OTEL_EXPORTER_OTLP_ENDPOINT` is set; run events always carry the trace id.

Layout: `src/PartnerOs.Host` (API + workers), `src/Modules/*` (one project and one Postgres schema per bounded context, ADR-0014), `src/PartnerOs.SharedKernel`, `src/PartnerOs.Persistence` (EF Core wiring, outbox, ADR-0013), `tools/PartnerOs.Eval` (eval runner, ADR-0007), `tests/*`.

## Docs

- **[STATUS](STATUS.md)**: where the project is, what is blocked, what is next
- [Change requests](docs/changes/README.md)

- [PRD – S1 Intake & Triage](docs/prd/S1-intake-triage.md)
- [PRD – S4 Team Cadence & Reports](docs/prd/S4-cadence-reports.md)
- [ADR index](docs/adr/README.md)
- [Evaluation: S1 golden set](eval/README.md)
- [Migration plan: legacy Notion queue → work instance](docs/migration/legacy-notion-queue.md)

## Instances

The same code runs as two separate instances, each with its own database (ADR-0011):

- **demo**: synthetic data, resettable, can be shown publicly.
- **work**: real use, only on employer-approved infrastructure. Its configuration never lives in this repository.

## Data boundary

This repository is a **public portfolio project**. It uses only synthetic data and mock source adapters. It contains no employer code, tickets, emails, customer names, internal hosts or credentials. See [ADR-0005](docs/adr/0005-synthetic-data-and-mock-adapters.md).
