# ADR-0002: Modular monolith on .NET 10 with bounded-context modules

- Status: Accepted. UI choice accepted 2026-12-14 (requirements session): React + Vite + TypeScript.
- Date: 2026-12-13
- Deciders: Tech Lead
- Related: PRD S1 §5, §8; design doc §4

## Context

- The system is built and run by one person (later perhaps 2–3) at 8–12 h/week.
- The domain boundaries (Intake, Requirements, Delivery, Quality, Release, Operations, Cadence, Governance) are hypotheses. S1 only exercises Intake and Governance.
- The author's strongest stack is C#/.NET, currently on .NET 10 at work. A goal of the project is a public .NET + AI portfolio piece.
- The pipeline is asynchronous: poll, then classify, then queue. Agent runs in later slices are long-running and must survive restarts.

## Decision

1. **One deployable ASP.NET Core application (.NET 10)** with one project per bounded context: `PartnerOs.Intake`, `PartnerOs.Governance`, and later the others. A thin `PartnerOs.Host` wires them together. A module exposes only a public contract (interfaces and DTOs) and integration events. A module never reads another module's tables.
2. **PostgreSQL** is the single database, with one schema per module.
3. **In-process integration events with a transactional outbox**, written in the same transaction as the state change and dispatched by a background worker. This gives at-least-once delivery, so handlers are idempotent.
4. **Background workers** (`IHostedService`) for polling and classification, with a bounded channel for back-pressure.
5. **UI: React + Vite + TypeScript** single-page app calling a REST API (accepted 2026-12-14; Blazor rejected, see the table). Node.js LTS is installed per user under `%USERPROFILE%`, not machine-wide.

## Options considered

| Option | Pros | Cons |
|---|---|---|
| Modular monolith + outbox (chosen) | Simple ops; boundaries enforced by project references; easy to split later | Discipline needed to keep modules apart |
| Microservices per context | Independent deploys | Distributed-systems cost with no team or scale to justify it |
| Durable workflow engine (Temporal) now | Strong durability for long agent runs | Extra infrastructure; S1 does not need it. Re-evaluate for S2 |
| Python (FastAPI) backend | Richest AI ecosystem | Gives up the main differentiator (.NET depth) |
| Blazor UI | One language | Weaker fit with the planned S2 UI work; smaller ecosystem for data-heavy tables |

## Consequences

- Positive: fast iteration; module boundaries are testable with architecture tests (for example NetArchTest) in CI.
- Negative: a single process means one noisy module can affect others. This is mitigated by bounded channels and per-module worker limits.
- Follow-ups: an architecture test that forbids cross-module references; an outbox dispatcher with retry and a dead-letter table; the UI spike to settle point 5.

## How we will know it was wrong

S2 agent runs need long, resumable waits (hours or days) that the outbox and worker model handles poorly. That is the trigger to revisit the Temporal option. Another trigger: a module that needs independent scaling.
