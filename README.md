# Partner OS

An engineering delivery system in which a Tech Lead works with role-scoped AI agents. It grows out of a personal `/partner` Claude Code orchestrator into a service with state, policy, approvals and evaluation.

> Status: **S1 – Intake & Triage**. Design phase: the PRD and ADRs are written, and there is no code yet.
> Overall design: `aipaths/path101/03_Partner_Scrum_Agent_System.md`.

## Slices

| Slice | Scope | Status |
|---|---|---|
| **S1** Intake & Triage Console | Collect signals from several sources, then dedupe, link, classify and send them to a review queue | 📝 PRD + ADRs |
| S2 Ticket-to-Release | analyze → design → implement → QA → review → staging | — |
| S3 Ops Loop | alert → read-only diagnosis → RCA draft → fix ticket | — |
| S4 Sprint Cadence | refinement, planning, daily, review, retro, metrics | — |

## Docs

- [PRD – S1 Intake & Triage](docs/prd/S1-intake-triage.md)
- [ADR index](docs/adr/README.md)
- [Evaluation: S1 golden set](eval/README.md)
- [Migration plan: legacy Notion queue → work instance](docs/migration/legacy-notion-queue.md)

## Instances

The same code runs as two separate instances, each with its own database (ADR-0011):

- **demo**: synthetic data, resettable, can be shown publicly.
- **work**: real use, only on employer-approved infrastructure. Its configuration never lives in this repository.

## Data boundary

This repository is a **public portfolio project**. It uses only synthetic data and mock source adapters. It contains no employer code, tickets, emails, customer names, internal hosts or credentials. See [ADR-0005](docs/adr/0005-synthetic-data-and-mock-adapters.md).
